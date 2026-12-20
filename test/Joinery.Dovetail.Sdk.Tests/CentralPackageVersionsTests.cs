using System.Text.Json;
using System.Xml.Linq;
using Microsoft.Build.Utilities.ProjectCreation;
using TUnit.Core.Exceptions;

namespace Joinery.Dovetail.Sdk.Tests;

/// <summary>
/// <c>DovetailEnableCentralPackageVersions</c>: under central package management the Dovetail SDKs keep the versions of the third-party
/// packages they add (here ConsoleAppFramework and Microsoft.Extensions.Hosting, which <c>Joinery.Dovetail.Sdk.Console</c> adds) in
/// <c>Dovetail.Packages.props</c>, a file beside the repository's root <c>Directory.Packages.props</c> that restore writes and the repository
/// commits. Each test scaffolds a repository (a <c>.git</c> folder, a <c>Directory.Packages.props</c> and a <c>Directory.Build.props</c>
/// that turns the flag on) and drives it with <c>dotnet restore</c> and <c>dotnet build</c>, as a developer or a continuous integration
/// build would.
/// </summary>
public class CentralPackageVersionsTests
{
    private const string ConsoleSdk = "Joinery.Dovetail.Sdk.Console";
    private const string FileName = "Dovetail.Packages.props";
    private const string ConsoleAppFramework = "ConsoleAppFramework";
    private const string Hosting = "Microsoft.Extensions.Hosting";
    private const string ModularPipelines = "ModularPipelines";
    private const string Serilog = "Serilog";

    // The conditions of the entries Dovetail writes for a package with a version per target framework.
    private const string Net11Condition = "$([MSBuild]::IsTargetFrameworkCompatible('$(TargetFramework)', 'net11.0'))";

    // The SDK's pins: the versions this repository's Directory.Packages.props had when the SDKs were packed.
    private static string ConsoleAppFrameworkPin => Config.CentralPackageVersion(ConsoleAppFramework, "net10.0");
    private static string HostingNet10Pin => Config.CentralPackageVersion(Hosting, "net10.0");
    private static string HostingNet11Pin => Config.CentralPackageVersion(Hosting, "net11.0");
    private static string ModularPipelinesPin => Config.CentralPackageVersion(ModularPipelines, "net11.0");

    // A real ConsoleAppFramework release below the SDK's pin, for the tests that need one restore can find.
    private const string OlderConsoleAppFrameworkVersion = "5.8.0";

    [Test]
    public async Task MultiTargetingConsumer_GetsAnEntryPerTargetFramework()
    {
        using var project = Repository();
        AddConsoleApp(project, "app", "net10.0");
        AddConsoleApp(project, "multi", "net10.0;net11.0");
        AddSolution(project, "app", "multi");
        var story = new Story(project);

        await story.Dotnet("A restore of the solution writes the file", "restore repo.slnx");

        await story.Verify();
    }

    [Test]
    public async Task FirstRestore_RestoresTheSdkPin_AndTheFileTakesOverFromTheNextEvaluation()
    {
        using var project = Repository();
        AddConsoleApp(project, "app", "net10.0");
        var story = new Story(project);

        await story.Dotnet("The restore that writes the file restores the SDK's pins", "restore", "app", resolved: ["app"]);

        // From then on the file decides: a version above the SDK's pin is the project's version, and is never lowered.
        SetVersion(project, ConsoleAppFramework, "99.0.0");
        await story.Evaluate("A version above the pin, set in the file, is the project's version", "app", ConsoleAppFramework);

        await story.Verify();
    }

    [Test]
    public async Task MissingEntry_OnAContinuousIntegrationBuild_FailsRestore_AndWritesNothing()
    {
        using var project = Repository();
        AddConsoleApp(project, "app", "net10.0");
        var story = new Story(project);

        await story.Dotnet("A continuous integration restore fails and writes nothing", "restore -p:ContinuousIntegrationBuild=true", "app", fails: true);

        await story.Verify();
    }

    [Test]
    public async Task EntryAddedByARestoreThatWasNotContinuousIntegration_FailsTheContinuousIntegrationBuild()
    {
        using var project = Repository();
        AddConsoleApp(project, "app", "net10.0");
        var story = new Story(project);

        // ContinuousIntegrationBuild set where restore can't see it (a package's props, say): restore writes the file.
        await story.Dotnet("Restore does not know it is a continuous integration build", "restore", "app");
        await story.Dotnet("The build does, and fails", "build --no-restore -p:ContinuousIntegrationBuild=true", "app", fails: true);

        await story.Verify();
    }

    [Test]
    public async Task VersionBelowTheSdkPin_IsRaisedByALocalRestore()
    {
        using var project = Repository();
        AddConsoleApp(project, "app", "net10.0");
        var story = new Story(project);
        await story.Dotnet("The first restore", "restore", "app");
        SetVersion(project, ConsoleAppFramework, OlderConsoleAppFrameworkVersion);

        await story.Dotnet($"A restore after {ConsoleAppFramework} was set to {OlderConsoleAppFrameworkVersion}", "restore", "app", resolved: ["app"]);

        await story.Verify();
    }

    [Test]
    public async Task VersionBelowTheSdkPin_OnAContinuousIntegrationBuild_UsesThePin_AndLeavesTheFile()
    {
        using var project = Repository();
        AddConsoleApp(project, "app", "net10.0");
        var story = new Story(project);
        await story.Dotnet("The first restore", "restore", "app");
        SetVersion(project, ConsoleAppFramework, OlderConsoleAppFrameworkVersion);

        await story.Dotnet(
            $"A continuous integration restore after {ConsoleAppFramework} was set to {OlderConsoleAppFrameworkVersion}",
            "restore -p:ContinuousIntegrationBuild=true",
            "app",
            resolved: ["app"]
        );

        await story.Verify();
    }

    [Test]
    public async Task PackagePinnedByTheRepository_WinsWithoutADuplicate_AndARestoreOfTheSolutionRemovesDovetailsEntry()
    {
        using var project = Repository();
        AddConsoleApp(project, "app", "net10.0");
        AddSolution(project, "app");
        var story = new Story(project);
        await story.Dotnet("The first restore of the solution", "restore repo.slnx");
        project.AddFile("Directory.Packages.props", DirectoryPackagesProps($"""<PackageVersion Include="{ConsoleAppFramework}" Version="{OlderConsoleAppFrameworkVersion}" />"""));

        // A restore of one project only ever adds: the entry stays, but the repository's version is the one restored.
        await story.Dotnet("Directory.Packages.props pins the package: a restore of one project keeps the entry", "restore", "app", resolved: ["app"]);
        await story.Dotnet("A restore of the solution removes it", "restore repo.slnx", resolved: ["app"]);

        await story.Verify();
    }

    [Test]
    public async Task PackageNoLongerRequired_IsRemovedByARestoreOfTheSolution_ButNotOfOneProject()
    {
        using var project = Repository();
        AddConsoleApp(project, "app", "net10.0");
        AddConsoleApp(project, "multi", "net10.0;net11.0");
        AddSolution(project, "app", "multi");
        var story = new Story(project);
        await story.Dotnet("The first restore of the solution", "restore repo.slnx");

        // The only project on net11.0 leaves the repository.
        Directory.Delete(Path.Combine(project.Directory, "multi"), recursive: true);
        AddSolution(project, "app");

        await story.Dotnet("The only project on net11.0 is gone: a restore of one project keeps its entry", "restore", "app");
        await story.Dotnet("A restore of the solution removes it", "restore repo.slnx");

        await story.Verify();
    }

    [Test]
    public async Task VersionPropertySetWithTheFlagOn_IsIgnored_WithAWarning()
    {
        using var project = Repository(versionProperty: OlderConsoleAppFrameworkVersion);
        AddConsoleApp(project, "app", "net10.0", buildable: true);
        var story = new Story(project);

        await project.BuildProject("app");

        story.Add(
            new
            {
                Step = $"A build with DovetailConsoleAppFrameworkVersion set to {OlderConsoleAppFrameworkVersion}",
                Warnings = project.Warnings("app").Where(z => z.StartsWith("DT00", StringComparison.Ordinal)).Select(story.Scrub).Order(StringComparer.Ordinal).ToArray(),
                File = story.File(),
                Resolved = story.Resolved(["app"]),
            }
        );

        await story.Verify();
    }

    [Test]
    public async Task FlagOff_ChangesNothing()
    {
        using var project = Repository(enable: false, versionProperty: OlderConsoleAppFrameworkVersion);
        AddConsoleApp(project, "app", "net10.0");
        AddSolution(project, "app");

        await VerifyUnchanged(project);
    }

    [Test]
    public async Task ConsumerWithoutCentralPackageManagement_ChangesNothing()
    {
        using var project = Repository(centralPackageManagement: false, versionProperty: OlderConsoleAppFrameworkVersion);
        AddConsoleApp(project, "app", "net10.0");
        AddSolution(project, "app");

        await VerifyUnchanged(project);
    }

    [Test]
    public async Task TwoProjectsRestoringAtOnce_LeaveAWellFormedFileWithBothEntries()
    {
        using var project = Repository();
        AddConsoleApp(project, "app10", "net10.0");
        AddConsoleApp(project, "app11", "net11.0");

        var restores = await Task.WhenAll(project.Dotnet("restore", "app10"), project.Dotnet("restore", "app11"));

        foreach (var restore in restores.Where(z => z.ExitCode != 0))
        {
            throw new TUnitException($"dotnet restore failed:\n{restore.Output}");
        }

        // Whichever restore wrote first, the entries are the same (parsing the file fails on a torn write; a lost update leaves one
        // project's entry out); the order of the groups, and what each restore logged, depend on which came first.
        await Verify(
            new
            {
                Entries = Entries(project).Select(ScrubNamedPins).Order(StringComparer.Ordinal).ToArray(),
                TemporaryFiles = Directory.EnumerateFiles(project.Directory, "*.tmp").Select(Path.GetFileName).ToArray(),
            }
        );
    }

    [Test]
    public async Task VersionAboveTheSdkPin_IsNeverLoweredByARestore()
    {
        using var project = Repository();
        AddConsoleApp(project, "app", "net10.0");
        // The Hosting entry is missing, so restore has to write the file, and goes over the ConsoleAppFramework entry while it does.
        WriteDovetailPackagesProps(project, Group(null, (ConsoleAppFramework, "99.0.0")));
        var story = new Story(project);

        // No ConsoleAppFramework 99.0.0 exists (NU1102), but the file is written before NuGet looks for packages.
        await story.Dotnet("A restore adds the missing entry and leaves the version above the pin", "restore", "app", fails: true);

        await story.Verify();
    }

    [Test]
    public async Task ProjectOnlyReachedThroughAReference_HasItsEntriesAddedByARestoreOfTheProjectThatReferencesIt()
    {
        using var project = Repository();
        AddConsoleApp(project, "app", "net10.0");
        project.AddProject(
            "tests/tests.csproj",
            ProjectCreator.Templates.SdkCsproj(targetFramework: "net10.0").ItemInclude("ProjectReference", "../app/app.csproj")
        );
        var story = new Story(project);

        await story.Dotnet("A continuous integration restore of the referencing project fails", "restore -p:ContinuousIntegrationBuild=true", "tests", fails: true);
        await story.Dotnet("A local restore of the referencing project adds the entries", "restore", "tests");

        await story.Verify();
    }

    // Only a restore of the solution knows what every project needs. Building, running or restoring one project never removes an
    // entry, however the build is started, even one that no project on disk needs.
    [Test]
    public async Task BuildOfOneProject_RemovesNothing_EvenWhatNoProjectNeeds()
    {
        using var project = Repository();
        AddConsoleApp(project, "app", "net10.0", buildable: true);
        AddSolution(project, "app");
        // ModularPipelines and the net11.0 entry: nothing on disk needs either.
        WriteDovetailPackagesProps(
            project,
            Group(null, (ConsoleAppFramework, ConsoleAppFrameworkPin), (ModularPipelines, ModularPipelinesPin)),
            Group("net10.0", (Hosting, HostingNet10Pin)),
            Group("net11.0", (Hosting, HostingNet11Pin))
        );
        var story = new Story(project);

        await story.Dotnet("A build in the project's folder, with its restore", "build", "app");
        await story.Dotnet("A build without a restore", "build --no-restore", "app");
        await story.Dotnet("A build of the project file from the repository's root", "build app/app.csproj");
        await story.Dotnet("msbuild with -restore", "msbuild app/app.csproj -restore -t:Build -v:m -nologo");
        await story.Dotnet("A run of the project", "run --project app/app.csproj");
        await story.Dotnet("A restore of the solution is what removes them", "restore repo.slnx");

        await story.Verify();
    }

    [Test]
    public async Task ProjectOutsideTheSolution_KeepsTheEntriesItNeeds_WhileARestoreOfTheSolutionRemovesTheRest()
    {
        using var project = Repository();
        AddConsoleApp(project, "app", "net10.0");
        // On disk, but not in the solution: the only project on net11.0.
        AddConsoleApp(project, "other", "net11.0");
        AddSolution(project, "app");
        WriteDovetailPackagesProps(
            project,
            Group(null, (ConsoleAppFramework, ConsoleAppFrameworkPin), (ModularPipelines, ModularPipelinesPin)),
            Group("net10.0", (Hosting, HostingNet10Pin)),
            Group("net11.0", (Hosting, HostingNet11Pin))
        );
        var story = new Story(project);

        await story.Dotnet("A restore of the solution removes only what no project on disk needs", "restore repo.slnx");

        await story.Verify();
    }

    [Test]
    public async Task ProjectOutsideTheSolutionThatCannotBeEvaluated_FailsNothing_AndRemovesNothing()
    {
        using var project = Repository();
        AddConsoleApp(project, "app", "net10.0");
        AddSolution(project, "app");
        // Not in the solution, and not even XML (a template, a deliberately broken test asset).
        project.AddFile("broken/broken.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup>");
        WriteDovetailPackagesProps(
            project,
            Group(null, (ConsoleAppFramework, ConsoleAppFrameworkPin), (ModularPipelines, ModularPipelinesPin)),
            Group("net10.0", (Hosting, HostingNet10Pin))
        );
        var story = new Story(project);

        await story.Dotnet("A restore of the solution succeeds and removes nothing", "restore repo.slnx");

        await story.Verify();
    }

    [Test]
    public async Task EntryUnderACondition_OfTheRepository_IsKept_AndATargetFrameworkItLeavesOutGetsDovetailsEntry()
    {
        using var project = Repository();
        AddConsoleApp(project, "app", "net10.0");
        WriteDovetailPackagesProps(
            project,
            """
              <!-- the repository's notes -->
              <PropertyGroup>
                <RepositoryNote>kept</RepositoryNote>
              </PropertyGroup>
              <ItemGroup Label="Dovetail">
                <!-- pinned for a reason -->
            """ + $"""
                <PackageVersion Include="{ConsoleAppFramework}" Version="{ConsoleAppFrameworkPin}" />
              </ItemGroup>
              <ItemGroup Condition="'$(TargetFramework)' == 'net9.0'">
                <PackageVersion Include="{Hosting}" Version="9.0.0" />
              </ItemGroup>
            """
        );
        var story = new Story(project);

        // Edited in place: what the repository wrote stays.
        await story.Dotnet("A restore adds the entry the project's target framework needs", "restore", "app");
        await story.Dotnet("The file now has what a continuous integration restore needs", "restore -p:ContinuousIntegrationBuild=true", "app");

        await story.Verify();
    }

    /// <summary>
    /// The Microsoft SDK mirrors import Directory.Packages.props before they chain Joinery.Dovetail.Sdk, so each ships and registers its own
    /// copy of the file that imports Dovetail.Packages.props; Joinery.Dovetail.Sdk.ModularPipelines chains Joinery.Dovetail.Sdk. Either
    /// way the file comes first: a <c>PackageVersion Update</c> in Directory.Packages.props changes its entry, and that version is held.
    /// Every SDK gives the one snapshot.
    /// </summary>
    [Test]
    [Arguments("Joinery.Dovetail.Sdk.Web", "net10.0")]
    [Arguments("Joinery.Dovetail.Sdk.Worker", "net10.0")]
    [Arguments("Joinery.Dovetail.Sdk.ModularPipelines", "net11.0")]
    public async Task TheFileComesBeforeDirectoryPackagesProps(string sdk, string targetFramework)
    {
        using var project = Repository();
        project.AddFile(
            "Directory.Packages.props",
            DirectoryPackagesProps($"""<PackageVersion Update="{ConsoleAppFramework}" Version="{OlderConsoleAppFrameworkVersion}" />""")
        );
        WriteDovetailPackagesProps(project, Group(null, (ConsoleAppFramework, ConsoleAppFrameworkPin)));
        // A versionless reference of the project's own, which the entry serves.
        project.AddProject(
            "app/app.csproj",
            ProjectCreator.Templates.SdkCsproj(sdk: sdk, targetFramework: targetFramework).ItemInclude("PackageReference", ConsoleAppFramework)
        );
        var story = new Story(project);

        await story.Evaluate("Directory.Packages.props updates the entry of the file", "app", ConsoleAppFramework);

        await story.Verify().IgnoreParametersForVerified();
    }

    [Test]
    public async Task ModularPipelinesSdk_TakesModularPipelinesFromTheFile()
    {
        using var project = Repository();
        WriteDovetailPackagesProps(project, Group(null, (ModularPipelines, ModularPipelinesPin)));
        project.AddProject("build/build.csproj", ProjectCreator.Templates.SdkCsproj(sdk: "Joinery.Dovetail.Sdk.ModularPipelines", targetFramework: "net11.0"));
        var story = new Story(project);

        await story.Evaluate("The pipeline project takes ModularPipelines from the file", "build", ModularPipelines);

        await story.Verify();
    }

    // Another library (an MSBuild SDK, a package's build assets, or the repository itself) declares a package for the file.
    [Test]
    public async Task PackageContributedThroughDovetailCentralPackageVersion_IsAddedForAProjectThatReferencesItWithoutAVersion()
    {
        using var project = Repository(contributed: $"""<DovetailCentralPackageVersion Include="{Serilog}" Version="4.2.0" />""");
        AddConsoleApp(project, "plain", "net10.0");
        project.AddProject(
            "app/app.csproj",
            ProjectCreator.Templates.SdkCsproj(sdk: ConsoleSdk, targetFramework: "net10.0").ItemInclude("PackageReference", Serilog)
        );
        AddSolution(project, "plain", "app");
        var story = new Story(project);

        await story.Dotnet("The restore that writes the entry restores the contributor's pin", "restore repo.slnx", resolved: ["app"]);

        // No project references it any more: a restore of the solution removes the entry.
        project.AddProject("app/app.csproj", ProjectCreator.Templates.SdkCsproj(sdk: ConsoleSdk, targetFramework: "net10.0"));
        await story.Dotnet("No project references it any more: a restore of the solution removes the entry", "restore repo.slnx");

        await story.Verify();
    }

    // A contributor's pins name the target frameworks themselves: a base one, then one from each target framework on. Nothing knows
    // net11.0 or net12.0 by name, and a range no project is in (net12.0 and later) gets no entry.
    [Test]
    public async Task PackageContributedWithAPinPerTargetFramework_GetsAnEntryForEachRangeAProjectIsIn()
    {
        using var project = Repository(
            contributed: $"""
                <DovetailCentralPackageVersion Include="{Serilog}" Version="4.2.0" />
                <DovetailCentralPackageVersion Include="{Serilog}" Version="4.3.0" TargetFramework="net11.0" />
                <DovetailCentralPackageVersion Include="{Serilog}" Version="99.0.0" TargetFramework="net12.0" />
                """
        );
        foreach (var (name, targetFramework) in new[] { ("app10", "net10.0"), ("app11", "net11.0") })
        {
            project.AddProject(
                $"{name}/{name}.csproj",
                ProjectCreator.Templates.SdkCsproj(sdk: ConsoleSdk, targetFramework: targetFramework).ItemInclude("PackageReference", Serilog)
            );
        }

        AddSolution(project, "app10", "app11");
        var story = new Story(project);

        await story.Dotnet("The restore that writes the entries restores each project's pin", "restore repo.slnx", resolved: ["app10", "app11"]);
        await story.Dotnet("The next restore takes both from the file and changes nothing", "restore repo.slnx", resolved: ["app10", "app11"]);

        // The only project on net11.0 stops referencing it.
        project.AddProject("app11/app11.csproj", ProjectCreator.Templates.SdkCsproj(sdk: ConsoleSdk, targetFramework: "net11.0"));
        await story.Dotnet("No project on net11.0 references it any more: a restore of the solution removes that entry alone", "restore repo.slnx");

        await story.Verify();
    }

    // A Directory.Build.props or Directory.Build.targets that references a package keeps its entry, whether or not a project of the
    // solution gets the reference: the file reaches projects no restore of the solution evaluates.
    [Test]
    [Arguments("Directory.Build.props")]
    [Arguments("Directory.Build.targets")]
    public async Task PackageReferencedFromADirectoryBuildFile_IsAdded_AndIsKeptWhileTheFileReferencesIt(string file)
    {
        const string reference = $"""<PackageReference Include="{Serilog}" Condition="'$(UsesSerilog)' == 'true'" />""";
        const string contribution = $"""<DovetailCentralPackageVersion Include="{Serilog}" Version="4.2.0" />""";
        var inProps = file == "Directory.Build.props";
        using var project = Repository(contributed: inProps ? contribution + reference : contribution);
        if (!inProps)
        {
            project.AddFile(file, $"<Project><ItemGroup>{reference}</ItemGroup></Project>");
        }

        AddConsoleApp(project, "plain", "net10.0");
        project.AddProject("app/app.csproj", ProjectCreator.Templates.SdkCsproj(sdk: ConsoleSdk, targetFramework: "net10.0").Property("UsesSerilog", "true"));
        AddSolution(project, "plain", "app");
        var story = new Story(project);

        await story.Dotnet("A project that gets the reference from the file has the entry added", "restore repo.slnx", resolved: ["app"]);

        project.AddProject("app/app.csproj", ProjectCreator.Templates.SdkCsproj(sdk: ConsoleSdk, targetFramework: "net10.0"));
        await story.Dotnet("No project gets the reference any more, but the file still has it: the entry stays", "restore repo.slnx");

        if (inProps)
        {
            using var without = Repository(contributed: contribution);
            project.AddFile(file, without.ReadFile(file));
        }
        else
        {
            project.AddFile(file, "<Project />");
        }

        await story.Dotnet("The file no longer references it: a restore of the solution removes the entry", "restore repo.slnx");

        await story.Verify().IgnoreParametersForVerified();
    }

    // With the feature off the SDK adds ConsoleAppFramework as it always has: an implicit reference at DovetailConsoleAppFrameworkVersion.
    private static async Task VerifyUnchanged(SdkTestProject project)
    {
        var story = new Story(project);

        await story.Dotnet("A restore of the solution", "restore repo.slnx", resolved: ["app"]);
        await story.Evaluate("The SDK's implicit reference, at DovetailConsoleAppFrameworkVersion", "app", ConsoleAppFramework);

        await story.Verify();
    }

    /// <summary>
    /// What a test did to a repository, step by step, as one snapshot: after each <c>dotnet</c> command whether it succeeded, the
    /// diagnostics and messages of the feature it printed, Dovetail.Packages.props as it left it and the versions it restored; after an
    /// evaluation, the items of a package. The SDK's pins and the repository's path are placeholders.
    /// </summary>
    private sealed class Story(SdkTestProject project)
    {
        // DT0020 to DT0023 are the feature's own; the others are the ones a test expects (NU1102) or must never see.
        private static readonly System.Text.RegularExpressions.Regex Diagnostic = new(
            @"(?<severity>error|warning) (?<code>DT\d{4}|NU1102|NU1506|MSB4025)(?:: (?<text>.*?))?(?: \[[^\]]*\])?$",
            System.Text.RegularExpressions.RegexOptions.CultureInvariant
        );

        // The entries a DT0020 lists come in no particular order.
        private static readonly System.Text.RegularExpressions.Regex NoVersionFor = new(
            "(?<=no version for )(?<entries>.+?)(?=, which )",
            System.Text.RegularExpressions.RegexOptions.CultureInvariant
        );

        private readonly List<object> _steps = [];

        public void Add(object step) => _steps.Add(step);

        public SettingsTask Verify() => Verifier.Verify(_steps);

        /// <summary>
        /// Runs <c>dotnet</c> from <paramref name="relativePath"/>; it has to succeed unless it <paramref name="fails"/>, and then it has to fail.
        /// </summary>
        public async Task Dotnet(string step, string arguments, string relativePath = "", bool fails = false, string[]? resolved = null)
        {
            var result = await project.Dotnet(arguments, relativePath);
            if (result.ExitCode == 0 == fails)
            {
                throw new TUnitException($"dotnet {arguments} {( fails ? "succeeded" : "failed" )} in '{relativePath}':\n{result.Output}");
            }

            var lines = result.Output.Split('\n').Select(z => z.Trim()).ToArray();
            _steps.Add(
                new
                {
                    Step = step,
                    Command = relativePath.Length == 0 ? $"dotnet {arguments}" : $"dotnet {arguments} (in {relativePath})",
                    Succeeded = result.ExitCode == 0,
                    Diagnostics = lines.Select(z => Diagnostic.Match(z))
                       .Where(z => z.Success)
                       // Only the feature's own diagnostics have a text that is the same on every machine.
                       .Select(z => z.Groups["code"].Value.StartsWith("DT", StringComparison.Ordinal)
                            ? $"{z.Groups["severity"].Value} {z.Groups["code"].Value}: {Scrub(z.Groups["text"].Value)}"
                            : $"{z.Groups["severity"].Value} {z.Groups["code"].Value}")
                       .Distinct(StringComparer.Ordinal)
                       .Order(StringComparer.Ordinal)
                       .ToArray(),
                    Messages = lines.Where(z => z.StartsWith("Dovetail: ", StringComparison.Ordinal))
                       .Select(Scrub)
                       .Distinct(StringComparer.Ordinal)
                       .Order(StringComparer.Ordinal)
                       .ToArray(),
                    File = File(),
                    Resolved = Resolved(resolved ?? []),
                }
            );
        }

        /// <summary>
        /// The <c>PackageVersion</c> and the <c>PackageReference</c> of <paramref name="packageId"/> in the project at
        /// <paramref name="relativePath"/>, evaluated without a restore (which would change Dovetail.Packages.props).
        /// </summary>
        public async Task Evaluate(string step, string relativePath, string packageId)
        {
            const string arguments = "msbuild -getProperty:_DovetailCentralPackageVersionsActive -getItem:PackageVersion -getItem:PackageReference";
            var result = await project.Dotnet(arguments, relativePath);
            if (result.ExitCode != 0)
            {
                throw new TUnitException($"dotnet {arguments} failed in '{relativePath}':\n{result.Output}");
            }

            // The JSON, and nothing after it: the dotnet CLI can print a line once MSBuild has written it ("MSBuild server unavailable: ...").
            var reader = new Utf8JsonReader(
                System.Text.Encoding.UTF8.GetBytes(result.Output[result.Output.IndexOf('{', StringComparison.Ordinal)..]),
                new JsonReaderOptions { AllowMultipleValues = true, }
            );
            using var document = JsonDocument.ParseValue(ref reader);
            var evaluation = document.RootElement;
            _steps.Add(
                new
                {
                    Step = step,
                    Project = relativePath,
                    Active = evaluation.GetProperty("Properties").GetProperty("_DovetailCentralPackageVersionsActive").GetString(),
                    PackageVersion = Item(evaluation, "PackageVersion", packageId, "Version", "_DovetailManaged", "DefiningProjectFullPath"),
                    PackageReference = Item(evaluation, "PackageReference", packageId, "Version", "IsImplicitlyDefined"),
                }
            );
        }

        /// <summary>Dovetail.Packages.props, with the SDK's pins as placeholders.</summary>
        public string File() =>
            System.IO.File.Exists(Path.Combine(project.Directory, FileName)) ? ScrubPins(project.ReadFile(FileName)) : "(no file)";

        /// <summary>The versions the last restore of each project resolved for the packages the tests are about.</summary>
        public SortedDictionary<string, SortedDictionary<string, string>> Resolved(string[] projects)
        {
            var resolved = new SortedDictionary<string, SortedDictionary<string, string>>(StringComparer.Ordinal);
            foreach (var relativePath in projects)
            {
                using var assets = JsonDocument.Parse(project.ReadFile(Path.Combine(relativePath, "obj", "project.assets.json")));
                resolved[relativePath] = new(
                    assets.RootElement.GetProperty("libraries")
                       .EnumerateObject()
                       .Select(library => library.Name.Split('/'))
                       .Where(library => Pins.Any(pin => string.Equals(pin.PackageId, library[0], StringComparison.OrdinalIgnoreCase)) || library[0] == Serilog)
                       .ToDictionary(library => library[0], library => Placeholder(library[0], library[1])),
                    StringComparer.Ordinal
                );
            }

            return resolved;
        }

        /// <summary>A line of output without what differs between machines and runs: the repository's path, the SDK's pins, and the order of a list.</summary>
        public string Scrub(string text) =>
            NoVersionFor.Replace(
                ScrubNamedPins(text.Replace("/private" + project.Directory, "{repository}", StringComparison.Ordinal).Replace(project.Directory, "{repository}", StringComparison.Ordinal)),
                match => string.Join(", ", match.Groups["entries"].Value.Split(", ").Order(StringComparer.Ordinal))
            );

        private static SortedDictionary<string, string>? Item(JsonElement evaluation, string itemType, string identity, params string[] metadata)
        {
            var item = evaluation.GetProperty("Items").GetProperty(itemType)
               .EnumerateArray()
               .SingleOrDefault(item => item.GetProperty("Identity").GetString() == identity);
            if (item.ValueKind == JsonValueKind.Undefined)
            {
                return null;
            }

            var values = new SortedDictionary<string, string>(StringComparer.Ordinal);
            foreach (var name in metadata)
            {
                if (item.TryGetProperty(name, out var value))
                {
                    var text = value.GetString() ?? "";
                    values[name] = name switch
                    {
                        "Version" => Placeholder(identity, text),
                        "DefiningProjectFullPath" => Path.GetFileName(text),
                        _ => text,
                    };
                }
            }

            return values;
        }
    }

    /// <summary>
    /// A repository: a <c>.git</c> folder (Dovetail.Packages.props never leaves it), a <c>Directory.Packages.props</c> (unless
    /// <paramref name="centralPackageManagement"/> is off) and a <c>Directory.Build.props</c> that turns the flag on (unless
    /// <paramref name="enable"/> is off) and sets <c>DovetailConsoleAppFrameworkVersion</c> to <paramref name="versionProperty"/>.
    /// </summary>
    private static SdkTestProject Repository(bool enable = true, bool centralPackageManagement = true, string? versionProperty = null, string contributed = "")
    {
        var project = new SdkTestProject();
        project.AddFile(".git/HEAD", "ref: refs/heads/main\n");
        if (centralPackageManagement)
        {
            project.AddFile("Directory.Packages.props", DirectoryPackagesProps(""));
        }

        project.AddFile(
            "Directory.Build.props",
            $"""
            <Project>
              <PropertyGroup>
                {( enable ? "" : "<DovetailEnableCentralPackageVersions>false</DovetailEnableCentralPackageVersions>" )}
                {( versionProperty is null ? "" : $"<DovetailConsoleAppFrameworkVersion>{versionProperty}</DovetailConsoleAppFrameworkVersion>" )}
              </PropertyGroup>
              <ItemGroup>
                {contributed}
              </ItemGroup>
            </Project>
            """
        );
        return project;
    }

    private static string DirectoryPackagesProps(string entries) =>
        $"""
        <Project>
          <PropertyGroup>
            <ManagePackageVersionsCentrally>true</ManagePackageVersionsCentrally>
          </PropertyGroup>
          <ItemGroup>
            {entries}
          </ItemGroup>
        </Project>
        """;

    /// <summary>
    /// A <c>Joinery.Dovetail.Sdk.Console</c> application at <paramref name="name"/>, on <paramref name="targetFrameworks"/> (one, or several
    /// separated by <c>;</c>). One that has to build (<paramref name="buildable"/>) writes its own entry point.
    /// </summary>
    private static void AddConsoleApp(SdkTestProject project, string name, string targetFrameworks, bool buildable = false)
    {
        var multiTargeted = targetFrameworks.Contains(';', StringComparison.Ordinal);
        var app = ProjectCreator.Templates.SdkCsproj(sdk: ConsoleSdk, targetFramework: multiTargeted ? null : targetFrameworks);
        if (multiTargeted)
        {
            app.Property("TargetFrameworks", targetFrameworks);
        }

        if (buildable)
        {
            app.Property("DovetailUseDefaultProgram", "false");
            project.AddFile($"{name}/Program.cs", "System.Console.WriteLine(\"hello\");");
        }

        project.AddProject($"{name}/{name}.csproj", app);
    }

    private static void AddSolution(SdkTestProject project, params string[] names) =>
        project.AddFile(
            "repo.slnx",
            "<Solution>\n" + string.Concat(names.Select(name => $"  <Project Path=\"{name}/{name}.csproj\" />\n")) + "</Solution>\n"
        );

    /// <summary>
    /// The entries of Dovetail.Packages.props, each as <see cref="Entry"/> writes it (the target framework of an entry Dovetail writes for
    /// one, or the repository's own condition). Parsing it fails on a malformed file.
    /// </summary>
    private static IReadOnlyList<string> Entries(SdkTestProject project) =>
        XDocument.Parse(project.ReadFile(FileName))
           .Descendants("PackageVersion")
           .Select(
                entry => Entry(
                    entry.Attribute("Include")!.Value,
                    entry.Attribute("Version")!.Value,
                    entry.Parent!.Attribute("Condition")?.Value is not { } condition ? null
                    // Any other condition is the repository's own, named as it is.
                    : !condition.Contains("IsTargetFrameworkCompatible", StringComparison.Ordinal) ? condition
                    : condition.TrimStart().StartsWith('!') ? "net10.0"
                    : "net11.0"
                )
            )
           .ToArray();

    /// <summary>Dovetail.Packages.props as a repository (or an earlier restore) left it.</summary>
    private static void WriteDovetailPackagesProps(SdkTestProject project, params string[] content) =>
        project.AddFile(FileName, "<Project>\n" + string.Concat(content) + "</Project>\n");

    /// <summary>An item group of entries: without a condition, or with the one Dovetail writes for <paramref name="targetFramework"/>.</summary>
    private static string Group(string? targetFramework, params (string PackageId, string Version)[] entries) =>
        ( targetFramework switch
        {
            null => "  <ItemGroup>\n",
            "net10.0" => $"  <ItemGroup Condition=\"!{Net11Condition}\">\n",
            _ => $"  <ItemGroup Condition=\"{Net11Condition}\">\n",
        } )
      + string.Concat(entries.Select(entry => $"    <PackageVersion Include=\"{entry.PackageId}\" Version=\"{entry.Version}\" />\n"))
      + "  </ItemGroup>\n";

    private static string Entry(string packageId, string version, string? targetFramework = null) =>
        targetFramework is null ? $"{packageId} {version}" : $"{packageId} {version} ({targetFramework})";

    // Dovetail.Packages.props as a developer (or Renovate) edits it.
    private static void SetVersion(SdkTestProject project, string packageId, string version)
    {
        var path = Path.Combine(project.Directory, FileName);
        var document = XDocument.Load(path);
        foreach (var entry in document.Descendants("PackageVersion").Where(z => z.Attribute("Include")?.Value == packageId))
        {
            entry.SetAttributeValue("Version", version);
        }

        document.Save(path);
    }

    // The SDK's pins, each with the placeholder a snapshot shows for it, so a dependency update doesn't change the snapshots; a version
    // that isn't the pin stays as it is.
    private static (string PackageId, string Version, string Placeholder)[] Pins =>
    [
        (ConsoleAppFramework, ConsoleAppFrameworkPin, "{consoleappframework-version}"),
        (Hosting, HostingNet10Pin, "{net10.0-microsoft-extensions-hosting-version}"),
        (Hosting, HostingNet11Pin, "{net11.0-microsoft-extensions-hosting-version}"),
        (ModularPipelines, ModularPipelinesPin, "{modularpipelines-version}"),
    ];

    private static string Placeholder(string packageId, string version) =>
        Pins.Where(pin => string.Equals(pin.PackageId, packageId, StringComparison.OrdinalIgnoreCase) && pin.Version == version)
           .Select(pin => pin.Placeholder)
           .FirstOrDefault(version);

    private static string ScrubPins(string text) =>
        Pins.Aggregate(text, (current, pin) => current.Replace(Attributes(pin.PackageId, pin.Version), Attributes(pin.PackageId, pin.Placeholder), StringComparison.Ordinal));

    // The pins as a message (and Entry) writes them: the package, a space, the version.
    private static string ScrubNamedPins(string text) =>
        Pins.Aggregate(text, (current, pin) => current.Replace($"{pin.PackageId} {pin.Version}", $"{pin.PackageId} {pin.Placeholder}", StringComparison.Ordinal));

    private static string Attributes(string packageId, string version) => $"Include=\"{packageId}\" Version=\"{version}\"";
}

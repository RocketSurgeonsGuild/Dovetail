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

        await Succeeded(project, "restore repo.slnx");

        await Verify(ScrubPins(project.ReadFile(FileName)));
    }

    [Test]
    public async Task FirstRestore_RestoresTheSdkPin_AndTheFileTakesOverFromTheNextEvaluation()
    {
        using var project = Repository();
        AddConsoleApp(project, "app", "net10.0");

        await Succeeded(project, "restore", "app");

        // The restore that wrote the file restored the SDK's pins.
        await ResolvedVersion(project, "app", ConsoleAppFramework).Should().BeEqualTo(ConsoleAppFrameworkPin);
        await ResolvedVersion(project, "app", Hosting).Should().BeEqualTo(HostingNet10Pin);
        await Entries(project).Should().BeEquivalentTo([Entry(ConsoleAppFramework, ConsoleAppFrameworkPin), Entry(Hosting, HostingNet10Pin, "net10.0")]);

        // From then on the file decides: a version above the SDK's pin is the project's version, and is never lowered.
        SetVersion(project, ConsoleAppFramework, "99.0.0");
        var evaluation = await EvaluateWithoutRestore(project, "app");

        var packageVersion = ItemOf(evaluation, "PackageVersion", ConsoleAppFramework);
        await packageVersion["Version"].Should().BeEqualTo("99.0.0");
        await packageVersion["_DovetailManaged"].Should().BeEqualTo("true");
        await packageVersion["DefiningProjectFullPath"].Should().EndWith(FileName);
        var reference = ItemOf(evaluation, "PackageReference", ConsoleAppFramework);
        await reference["Version"].Should().BeEmpty();
        await reference.ContainsKey("IsImplicitlyDefined").Should().BeFalse();
    }

    [Test]
    public async Task MissingEntry_OnAContinuousIntegrationBuild_FailsRestore_AndWritesNothing()
    {
        using var project = Repository();
        AddConsoleApp(project, "app", "net10.0");

        var result = await project.Dotnet("restore -p:ContinuousIntegrationBuild=true", "app");

        await result.ExitCode.Should().NotBeEqualTo(0);
        await result.Output.Should().Contain("error DT0020");
        // Every missing entry, in no particular order; the one with a version per target framework names it.
        var missing = System.Text.RegularExpressions.Regex.Match(result.Output, "has no version for (?<entries>.+?), which app needs").Groups["entries"].Value;
        await missing.Split(", ").Should().BeEquivalentTo([ConsoleAppFramework, $"{Hosting} (net10.0)"]);
        await File.Exists(Path.Combine(project.Directory, FileName)).Should().BeFalse();
    }

    [Test]
    public async Task EntryAddedByARestoreThatWasNotContinuousIntegration_FailsTheContinuousIntegrationBuild()
    {
        using var project = Repository();
        AddConsoleApp(project, "app", "net10.0");

        // ContinuousIntegrationBuild set where restore can't see it (a package's props, say): restore writes the file.
        await Succeeded(project, "restore", "app");
        var result = await project.Dotnet("build --no-restore -p:ContinuousIntegrationBuild=true", "app");

        await result.ExitCode.Should().NotBeEqualTo(0);
        await result.Output.Should().Contain("error DT0020");
        await result.Output.Should().Contain("and restore added it on this continuous integration build");
    }

    [Test]
    public async Task VersionBelowTheSdkPin_IsRaisedByALocalRestore()
    {
        using var project = Repository();
        AddConsoleApp(project, "app", "net10.0");
        await Succeeded(project, "restore", "app");
        SetVersion(project, ConsoleAppFramework, OlderConsoleAppFrameworkVersion);

        await Succeeded(project, "restore", "app");

        await Entries(project).Should().BeEquivalentTo([Entry(ConsoleAppFramework, ConsoleAppFrameworkPin), Entry(Hosting, HostingNet10Pin, "net10.0")]);
        await ResolvedVersion(project, "app", ConsoleAppFramework).Should().BeEqualTo(ConsoleAppFrameworkPin);
    }

    [Test]
    public async Task VersionBelowTheSdkPin_OnAContinuousIntegrationBuild_UsesThePin_AndLeavesTheFile()
    {
        using var project = Repository();
        AddConsoleApp(project, "app", "net10.0");
        await Succeeded(project, "restore", "app");
        SetVersion(project, ConsoleAppFramework, OlderConsoleAppFrameworkVersion);
        var committed = project.ReadFile(FileName);

        await Succeeded(project, "restore -p:ContinuousIntegrationBuild=true", "app");

        await ResolvedVersion(project, "app", ConsoleAppFramework).Should().BeEqualTo(ConsoleAppFrameworkPin);
        await project.ReadFile(FileName).Should().BeEqualTo(committed);
    }

    [Test]
    public async Task PackagePinnedByTheRepository_WinsWithoutADuplicate_AndARestoreOfTheSolutionRemovesDovetailsEntry()
    {
        using var project = Repository();
        AddConsoleApp(project, "app", "net10.0");
        AddSolution(project, "app");
        await Succeeded(project, "restore repo.slnx");
        project.AddFile("Directory.Packages.props", DirectoryPackagesProps($"""<PackageVersion Include="{ConsoleAppFramework}" Version="{OlderConsoleAppFrameworkVersion}" />"""));

        // A restore of one project only ever adds: the entry stays, but the repository's version is the one restored.
        var single = await Succeeded(project, "restore", "app");
        await single.Should().NotContain("NU1506");
        await ResolvedVersion(project, "app", ConsoleAppFramework).Should().BeEqualTo(OlderConsoleAppFrameworkVersion);
        await Entries(project).Should().Contain(Entry(ConsoleAppFramework, ConsoleAppFrameworkPin));

        var solution = await Succeeded(project, "restore repo.slnx");
        await solution.Should().NotContain("NU1506");
        await ResolvedVersion(project, "app", ConsoleAppFramework).Should().BeEqualTo(OlderConsoleAppFrameworkVersion);
        await Entries(project).Should().BeEquivalentTo([Entry(Hosting, HostingNet10Pin, "net10.0")]);
    }

    [Test]
    public async Task PackageNoLongerRequired_IsRemovedByARestoreOfTheSolution_ButNotOfOneProject()
    {
        using var project = Repository();
        AddConsoleApp(project, "app", "net10.0");
        AddConsoleApp(project, "multi", "net10.0;net11.0");
        AddSolution(project, "app", "multi");
        await Succeeded(project, "restore repo.slnx");
        await Entries(project).Should().Contain(Entry(Hosting, HostingNet11Pin, "net11.0"));

        // The only project on net11.0 leaves the repository.
        Directory.Delete(Path.Combine(project.Directory, "multi"), recursive: true);
        AddSolution(project, "app");

        await Succeeded(project, "restore", "app");
        await Entries(project).Should().Contain(Entry(Hosting, HostingNet11Pin, "net11.0"));

        await Succeeded(project, "restore repo.slnx");
        await Entries(project).Should().BeEquivalentTo([Entry(ConsoleAppFramework, ConsoleAppFrameworkPin), Entry(Hosting, HostingNet10Pin, "net10.0")]);
    }

    [Test]
    public async Task VersionPropertySetWithTheFlagOn_IsIgnored_WithAWarning()
    {
        using var project = Repository(versionProperty: OlderConsoleAppFrameworkVersion);
        AddConsoleApp(project, "app", "net10.0", buildable: true);

        await project.BuildProject("app");

        // The message ends with the path of the file, which MSBuild may report through a symbolic link (macOS's /var -> /private/var).
        var warning = project.Warnings("app").Single(z => z.StartsWith("DT0021:", StringComparison.Ordinal));
        await warning.Should().StartWith(
            $"DT0021: Dovetail: DovetailConsoleAppFrameworkVersion is set to '{OlderConsoleAppFrameworkVersion}', but DovetailEnableCentralPackageVersions is on, so the version of {ConsoleAppFramework} comes from Dovetail.Packages.props and DovetailConsoleAppFrameworkVersion is ignored."
        );
        await ResolvedVersion(project, "app", ConsoleAppFramework).Should().BeEqualTo(ConsoleAppFrameworkPin);
    }

    [Test]
    public async Task FlagOff_ChangesNothing()
    {
        using var project = Repository(enable: false, versionProperty: OlderConsoleAppFrameworkVersion);
        AddConsoleApp(project, "app", "net10.0");
        AddSolution(project, "app");

        var restore = await Succeeded(project, "restore repo.slnx");

        await AssertUnchanged(project, restore);
    }

    [Test]
    public async Task ConsumerWithoutCentralPackageManagement_ChangesNothing()
    {
        using var project = Repository(centralPackageManagement: false, versionProperty: OlderConsoleAppFrameworkVersion);
        AddConsoleApp(project, "app", "net10.0");
        AddSolution(project, "app");

        var restore = await Succeeded(project, "restore repo.slnx");

        await AssertUnchanged(project, restore);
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

        // Entries parses the file, so a torn write fails here; a lost update leaves one project's entry out.
        await Entries(project).Should().BeEquivalentTo(
            [Entry(ConsoleAppFramework, ConsoleAppFrameworkPin), Entry(Hosting, HostingNet10Pin, "net10.0"), Entry(Hosting, HostingNet11Pin, "net11.0")]
        );
        await Directory.EnumerateFiles(project.Directory, "*.tmp").Should().BeEmpty();
    }

    [Test]
    public async Task VersionAboveTheSdkPin_IsNeverLoweredByARestore()
    {
        using var project = Repository();
        AddConsoleApp(project, "app", "net10.0");
        // The Hosting entry is missing, so restore has to write the file, and goes over the ConsoleAppFramework entry while it does.
        WriteDovetailPackagesProps(project, Group(null, (ConsoleAppFramework, "99.0.0")));

        // No ConsoleAppFramework 99.0.0 exists (NU1102), but the file is written before NuGet looks for packages.
        var restore = await project.Dotnet("restore", "app");

        await restore.Output.Should().Contain("NU1102");
        await Entries(project).Should().BeEquivalentTo([Entry(ConsoleAppFramework, "99.0.0"), Entry(Hosting, HostingNet10Pin, "net10.0")]);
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

        var continuousIntegration = await project.Dotnet("restore -p:ContinuousIntegrationBuild=true", "tests");
        await continuousIntegration.ExitCode.Should().NotBeEqualTo(0);
        await continuousIntegration.Output.Should().Contain("error DT0020");
        await File.Exists(Path.Combine(project.Directory, FileName)).Should().BeFalse();

        await Succeeded(project, "restore", "tests");
        await Entries(project).Should().BeEquivalentTo([Entry(ConsoleAppFramework, ConsoleAppFrameworkPin), Entry(Hosting, HostingNet10Pin, "net10.0")]);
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

        await Succeeded(project, "restore repo.slnx");

        await Entries(project).Should().BeEquivalentTo(
            [Entry(ConsoleAppFramework, ConsoleAppFrameworkPin), Entry(Hosting, HostingNet10Pin, "net10.0"), Entry(Hosting, HostingNet11Pin, "net11.0")]
        );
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

        var restore = await Succeeded(project, "restore repo.slnx");

        await restore.Should().NotContain("MSB4025");
        await Entries(project).Should().Contain(Entry(ModularPipelines, ModularPipelinesPin));
    }

    [Test]
    public async Task EntryUnderACondition_OfTheRepository_IsKept_AndATargetFrameworkItLeavesOutGetsDovetailsEntry()
    {
        using var project = Repository();
        AddConsoleApp(project, "app", "net10.0");
        const string RepositoryCondition = "'$(TargetFramework)' == 'net9.0'";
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
              <ItemGroup Condition="{RepositoryCondition}">
                <PackageVersion Include="{Hosting}" Version="9.0.0" />
              </ItemGroup>
            """
        );

        await Succeeded(project, "restore", "app");

        await Entries(project).Should().BeEquivalentTo(
            [Entry(ConsoleAppFramework, ConsoleAppFrameworkPin), Entry(Hosting, "9.0.0", RepositoryCondition), Entry(Hosting, HostingNet10Pin, "net10.0")]
        );
        // Edited in place: what the repository wrote stays.
        var file = project.ReadFile(FileName);
        await file.Should().Contain("<!-- the repository's notes -->");
        await file.Should().Contain("<RepositoryNote>kept</RepositoryNote>");
        await file.Should().Contain("<ItemGroup Label=\"Dovetail\">");
        await file.Should().Contain("<!-- pinned for a reason -->");
        // The committed file now has what the project needs.
        await Succeeded(project, "restore -p:ContinuousIntegrationBuild=true", "app");
    }

    /// <summary>
    /// The Microsoft SDK mirrors import Directory.Packages.props before they chain Joinery.Dovetail.Sdk, so each ships and registers its own
    /// copy of the file that imports Dovetail.Packages.props; Joinery.Dovetail.Sdk.ModularPipelines chains Joinery.Dovetail.Sdk. Either
    /// way the file comes first: a <c>PackageVersion Update</c> in Directory.Packages.props changes its entry, and that version is held.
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

        var evaluation = await EvaluateWithoutRestore(project, "app");

        await evaluation.GetProperty("Properties").GetProperty("_DovetailCentralPackageVersionsActive").GetString().Should().BeEqualTo("true");
        var packageVersion = ItemOf(evaluation, "PackageVersion", ConsoleAppFramework);
        await packageVersion["Version"].Should().BeEqualTo(OlderConsoleAppFrameworkVersion);
        await packageVersion["DefiningProjectFullPath"].Should().EndWith(FileName);
        await packageVersion.ContainsKey("_DovetailManaged").Should().BeFalse();
    }

    [Test]
    public async Task ModularPipelinesSdk_TakesModularPipelinesFromTheFile()
    {
        using var project = Repository();
        WriteDovetailPackagesProps(project, Group(null, (ModularPipelines, ModularPipelinesPin)));
        project.AddProject("build/build.csproj", ProjectCreator.Templates.SdkCsproj(sdk: "Joinery.Dovetail.Sdk.ModularPipelines", targetFramework: "net11.0"));

        var evaluation = await EvaluateWithoutRestore(project, "build");

        var packageVersion = ItemOf(evaluation, "PackageVersion", ModularPipelines);
        await packageVersion["Version"].Should().BeEqualTo(ModularPipelinesPin);
        await packageVersion["DefiningProjectFullPath"].Should().EndWith(FileName);
        await packageVersion["_DovetailManaged"].Should().BeEqualTo("true");
        var reference = ItemOf(evaluation, "PackageReference", ModularPipelines);
        await reference.ContainsKey("IsImplicitlyDefined").Should().BeFalse();
    }

    // Another library (an MSBuild SDK, a package's build assets, or the repository itself) declares a package for the file.
    [Test]
    public async Task PackageContributedThroughDovetailCentralPackageVersion_IsAddedForAProjectThatReferencesItWithoutAVersion()
    {
        const string serilog = "Serilog";
        const string serilogPin = "4.2.0";
        using var project = Repository(contributed: $"""<DovetailCentralPackageVersion Include="{serilog}" Version="{serilogPin}" />""");
        AddConsoleApp(project, "plain", "net10.0");
        project.AddProject(
            "app/app.csproj",
            ProjectCreator.Templates.SdkCsproj(sdk: ConsoleSdk, targetFramework: "net10.0").ItemInclude("PackageReference", serilog)
        );
        AddSolution(project, "plain", "app");

        await Succeeded(project, "restore repo.slnx");

        // The restore that wrote the entry restored the contributor's pin.
        await ResolvedVersion(project, "app", serilog).Should().BeEqualTo(serilogPin);
        await Entries(project).Should().Contain(Entry(serilog, serilogPin));

        // No project references it any more: a restore of the solution removes the entry.
        project.AddProject("app/app.csproj", ProjectCreator.Templates.SdkCsproj(sdk: ConsoleSdk, targetFramework: "net10.0"));
        await Succeeded(project, "restore repo.slnx");

        await Entries(project).Should().NotContain(Entry(serilog, serilogPin));
        await Entries(project).Should().Contain(Entry(ConsoleAppFramework, ConsoleAppFrameworkPin));
    }

    // With the feature off the SDK adds ConsoleAppFramework as it always has: an implicit reference at DovetailConsoleAppFrameworkVersion.
    private static async Task AssertUnchanged(SdkTestProject project, string restoreOutput)
    {
        await File.Exists(Path.Combine(project.Directory, FileName)).Should().BeFalse();
        // DT0020 to DT0023 are the feature's diagnostics.
        await restoreOutput.Should().NotContain("DT002");
        await restoreOutput.Should().NotContain(FileName);
        await ResolvedVersion(project, "app", ConsoleAppFramework).Should().BeEqualTo(OlderConsoleAppFrameworkVersion);

        var evaluation = await EvaluateWithoutRestore(project, "app");
        await evaluation.GetProperty("Properties").GetProperty("_DovetailCentralPackageVersionsActive").GetString().Should().BeEmpty();
        var reference = ItemOf(evaluation, "PackageReference", ConsoleAppFramework);
        await reference["Version"].Should().BeEqualTo(OlderConsoleAppFrameworkVersion);
        await reference["IsImplicitlyDefined"].Should().BeEqualTo("true");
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
                {( enable ? "<DovetailEnableCentralPackageVersions>true</DovetailEnableCentralPackageVersions>" : "" )}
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

    private static async Task<string> Succeeded(SdkTestProject project, string arguments, string relativePath = "")
    {
        var result = await project.Dotnet(arguments, relativePath);
        return result.ExitCode == 0 ? result.Output : throw new TUnitException($"dotnet {arguments} failed in '{relativePath}':\n{result.Output}");
    }

    /// <summary>The project's properties and items, evaluated without a restore (which would change Dovetail.Packages.props).</summary>
    private static async Task<JsonElement> EvaluateWithoutRestore(SdkTestProject project, string relativePath)
    {
        var output = await Succeeded(project, "msbuild -getProperty:_DovetailCentralPackageVersionsActive -getItem:PackageVersion -getItem:PackageReference", relativePath);
        // The JSON, and nothing after it: the dotnet CLI can print a line once MSBuild has written it ("MSBuild server unavailable: ...").
        var reader = new Utf8JsonReader(System.Text.Encoding.UTF8.GetBytes(output[output.IndexOf('{', StringComparison.Ordinal)..]), new JsonReaderOptions { AllowMultipleValues = true, });
        using var document = JsonDocument.ParseValue(ref reader);
        return document.RootElement.Clone();
    }

    private static IReadOnlyDictionary<string, string> ItemOf(JsonElement evaluation, string itemType, string identity) =>
        evaluation.GetProperty("Items").GetProperty(itemType)
           .EnumerateArray()
           .Single(item => item.GetProperty("Identity").GetString() == identity)
           .EnumerateObject()
           .ToDictionary(metadata => metadata.Name, metadata => metadata.Value.GetString() ?? "");

    /// <summary>The version of <paramref name="packageId"/> the last restore of the project at <paramref name="relativePath"/> resolved.</summary>
    private static string ResolvedVersion(SdkTestProject project, string relativePath, string packageId)
    {
        using var assets = JsonDocument.Parse(project.ReadFile(Path.Combine(relativePath, "obj", "project.assets.json")));
        return assets.RootElement.GetProperty("libraries")
                     .EnumerateObject()
                     .Select(library => library.Name.Split('/'))
                     .Single(library => string.Equals(library[0], packageId, StringComparison.OrdinalIgnoreCase))[1];
    }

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

    // The SDK's pins become placeholders, so a dependency update doesn't change the snapshot; a version that isn't the pin stays as it is.
    private static string ScrubPins(string text) =>
        text.Replace(Attributes(ConsoleAppFramework, ConsoleAppFrameworkPin), Attributes(ConsoleAppFramework, "{consoleappframework-version}"), StringComparison.Ordinal)
            .Replace(Attributes(Hosting, HostingNet10Pin), Attributes(Hosting, "{net10.0-microsoft-extensions-hosting-version}"), StringComparison.Ordinal)
            .Replace(Attributes(Hosting, HostingNet11Pin), Attributes(Hosting, "{net11.0-microsoft-extensions-hosting-version}"), StringComparison.Ordinal);

    private static string Attributes(string packageId, string version) => $"Include=\"{packageId}\" Version=\"{version}\"";
}

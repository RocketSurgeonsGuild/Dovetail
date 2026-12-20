using System.Diagnostics;
using System.Xml.Linq;
using Microsoft.Build.Logging.StructuredLogger;
using Microsoft.Build.Utilities.ProjectCreation;
using NuGet.Packaging;
using TUnit.Core.Exceptions;
using Task = System.Threading.Tasks.Task;

namespace Joinery.Dovetail.Sdk.Tests;

/// <summary>
/// A single NuGet package produced by <c>dotnet pack</c>, read back via
/// <see cref="PackageArchiveReader"/> (a <see cref="PackageReaderBase"/>)
/// so tests can assert on what actually landed inside the .nupkg rather than trusting the MSBuild
/// evaluation snapshot alone.
/// </summary>
public sealed record PackageVerificationResult(string PackageId, string Version, IReadOnlyList<string> Files);

/// <summary>
/// What a <c>dotnet</c> command run by <see cref="SdkTestProject.Dotnet"/> exited with, and what it wrote (standard output, then
/// standard error).
/// </summary>
public sealed record DotnetResult(int ExitCode, string Output);

/// <summary>
/// Scaffolds a throwaway consumer project wired to the packed SDKs in the repo's
/// <c>artifacts/</c> directory. Evaluation-level assertions run in-proc via the MSBuild
/// runtime and are snapshotted with Verify; end-to-end behavior (restore/build/run/test/pack)
/// goes through <see cref="Dotnet"/>.
/// </summary>
public sealed class SdkTestProject : IDisposable
{
    private readonly List<ProjectCreator> _projects = [];
    private readonly VerifySettings _settings;
    private readonly PackageRepository _repository;

    public string NugetArtifactsDirectory { get; }
    public string Directory { get; }

    public SdkTestProject(string? nugetArtifactsDirectory = null)
    {
        NugetArtifactsDirectory = nugetArtifactsDirectory ?? Config.NugetArtifactsDirectory;

        var id = Guid.NewGuid().ToString("N");
        Directory = Path.Combine(Path.GetTempPath(), "sdk-tests", id);
        System.IO.Directory.CreateDirectory(Directory);

        _repository = PackageRepository.Create(Directory, feeds: [new("https://api.nuget.org/v3/index.json"), new(NugetArtifactsDirectory)]);
        foreach (var package in System.IO.Directory.EnumerateFiles(NugetArtifactsDirectory, "*.nupkg"))
        {
            _repository.Package(new(package), out _);
        }

        // PackageRepository.Package() above eagerly extracts each nupkg into this project's
        // isolated global-packages-folder by re-serializing its own copy of the nuspec - and that
        // re-serialization drops the <dependencies> group entirely (confirmed by diffing against
        // the source nupkg's nuspec). NuGet trusts an already-extracted package folder and won't
        // re-read the real one from the Local1 feed, so every Dovetail package with NuGet
        // dependencies (e.g. Joinery.Dovetail.Hosting -> Microsoft.Extensions.Hosting) would silently lose
        // them for the rest of this test. Evict the pre-seeded copies so the real restore that
        // runs during VerifyProjects()/Dotnet is forced to extract fresh, correct ones.
        var globalPackagesFolder = Path.Combine(Directory, ".nuget", "packages");
        if (System.IO.Directory.Exists(globalPackagesFolder))
        {
            System.IO.Directory.Delete(globalPackagesFolder, recursive: true);
        }

        _settings = new VerifySettings();
        _settings.ScrubMember<PackageVerificationResult>(z => z.Version);
        // MSBuild resolves the entry project's own full path via the process's current directory,
        // which macOS reports through the /var,/tmp -> /private/var,/private/tmp symlink. Verify's
        // built-in TempPath scrubber only matches the unresolved Path.GetTempPath() form, so every
        // other (import-chain-derived) path gets normalized to {TempPath} but this one doesn't.
        // Scrub both forms - and the id - in a single pass, since separate ScrubLinesWithReplace
        // registrations each run against the original line rather than chaining.
        var tempPath = Path.GetTempPath();
        // The tests run once per target framework (see TargetFrameworksAttribute) against one shared snapshot.
        _settings.IgnoreConstructorParameters();
        _settings.ScrubLinesWithReplace(z => ScrubTargetFramework(z.Replace("/private" + tempPath, "{TempPath}").Replace(id, "{id}")));
        // A project that never references Joinery.Dovetail.Sdk has nothing pinning $(CustomAfterMicrosoftCommonTargets)
        // to a specific installed .NET SDK version - global.json's rollForward: latestMajor lets it float to
        // whatever's newest on the machine (e.g. a preview SDK), which would otherwise make the snapshot differ
        // across dev machines/CI runners with a different set of installed SDKs.
        _settings.ScrubLinesWithReplace(z => ScrubTargetFramework(System.Text.RegularExpressions.Regex.Replace(z, @".*/sdk/\d+\.\d+\.\d+[^/]*/", "/sdk/{dotnet-sdk-version}/")));

        // Joinery.Dovetail.Sdk.Azure.Functions imports Azure.Functions.Sdk at the version Directory.Packages.props pins, so its path is a
        // placeholder too (as the version is in Config's evaluation serializer). That package keeps its MSBuild SDK in a lower-case sdk/
        // folder, which a case-insensitive file system (macOS) reports as the Sdk/ MSBuild asked for: normalize it to the package's own name.
        _settings.ScrubLinesWithReplace(
            z => System.Text.RegularExpressions.Regex.Replace(
                System.Text.RegularExpressions.Regex.Replace(z, @"/azure\.functions\.sdk/[^/]+/(?i:sdk)/", "/azure.functions.sdk/{azure-functions-sdk-version}/sdk/"),
                @"/azure\.functions\.sdk/(?!\{azure-functions-sdk-version\}/)[^/]+/",
                "/azure.functions.sdk/{azure-functions-sdk-version}/"
            )
        );

        var version = Config.DotnetSdkVersion;

        var globalJson = GlobalJsonCreator.Create(new DirectoryInfo(Directory));
        foreach (var sdkName in _repository.Packages.Where(z => z.Id.StartsWith("Joinery.Dovetail.Sdk", StringComparison.OrdinalIgnoreCase)))
        {
            globalJson.MSBuildSdk(sdkName.Id, sdkName.Version);
            _settings.ScrubLinesWithReplace(z => z.Replace(sdkName.Version, "{sdk-version}"));
        }

        globalJson
            .TestRunner("Microsoft.Testing.Platform")
            .SdkVersion(version)
            .SdkRollForward(GlobalJsonSdkRollForward.LatestMajor)
            .Save();
    }

    /// <summary>
    /// Saves a project file to disk. When <paramref name="track"/> is <see langword="true"/>
    /// (the default) and the file is a .csproj, it's also registered for <see cref="VerifyProjects"/>
    /// / <see cref="VerifyProjectsAndPackages"/> to build independently. Pass <see langword="false"/>
    /// for a library that's meant to be built only transitively - via a <c>&lt;ProjectReference&gt;</c>
    /// from another tracked project - since building it standalone first would leave it "up to
    /// date" by the time the referencing project's own build runs, which skips regenerating its
    /// reference assembly (<c>obj/.../ref/{name}.dll</c>) and fails the referencing project's
    /// compile with CS0006.
    /// Create <paramref name="project"/> without a path (<c>ProjectCreator.Create()</c>): this sets it, and a path given at
    /// creation is shared with every other test that uses it (see Config.cs).
    /// </summary>
    public SdkTestProject AddProject(string path, ProjectCreator project, bool track = true)
    {
        project.Save(Path.Combine(Directory, path));
        if (track && project.FullPath.EndsWith(".csproj"))
        {
            _projects.Add(project);
        }
        return this;
    }

    public SdkTestProject AddFile(string path, string content)
    {
        var fullPath = Path.Combine(Directory, path);
        System.IO.Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        File.WriteAllText(fullPath, content);
        return this;
    }

    /// <summary>
    /// Builds every tracked project and verifies its evaluation snapshot, generated sources and output files. Passing
    /// <paramref name="files"/> (paths relative to the scaffold) verifies their text as well (see <see cref="FileTargets"/>).
    /// </summary>
    public async Task VerifyProjects(params string[] files)
    {
        var results = new List<ProjectEvaluationResult>();
        foreach (var project in _projects)
        {
            var relativePath = Path.GetDirectoryName(project.FullPath)!;
            results.Add(await BuildAndEvaluate(relativePath, "build"));
        }

        if (files.Length == 0)
        {
            await Verify(results, settings: _settings);
            return;
        }

        await Verify(results, FileTargets(files), settings: _settings);
    }

    /// <summary>
    /// Like <see cref="VerifyProjects"/>, but runs <c>dotnet pack</c> instead of <c>dotnet build</c>
    /// and additionally reads the resulting .nupkg back with <see cref="PackageArchiveReader"/> (a
    /// <see cref="PackageReaderBase"/>) to assert on the package identity and its
    /// actual file listing - the MSBuild evaluation snapshot alone can't tell you what a
    /// <c>Pack="true"</c>/<c>PackagePath</c> item actually produced inside the archive.
    /// </summary>
    public async Task VerifyProjectsAndPackages(params string[] files)
    {
        var results = new List<ProjectEvaluationResult>();
        var packages = new List<PackageVerificationResult>();
        foreach (var project in _projects)
        {
            var relativePath = Path.GetDirectoryName(project.FullPath)!;
            results.Add(await BuildAndEvaluate(relativePath, "pack"));

            packages.Add(ReadPackage(FindPackage(relativePath)));
        }

        if (files.Length == 0)
        {
            await Verify(new { Projects = results, Packages = packages }, settings: _settings);
            return;
        }

        await Verify(new { Projects = results, Packages = packages }, FileTargets(files), settings: _settings);
    }

    // The one .nupkg dotnet pack wrote under the project directory.
    private static string FindPackage(string projectDirectory)
    {
        string? found = null;
        foreach (var nupkg in System.IO.Directory.EnumerateFiles(projectDirectory, "*.nupkg", SearchOption.AllDirectories))
        {
            if (found is not null)
            {
                throw new TUnitException($"dotnet pack produced more than one .nupkg for {projectDirectory}");
            }

            found = nupkg;
        }

        return found ?? throw new TUnitException($"dotnet pack did not produce a .nupkg for {projectDirectory}");
    }

    /// <summary>
    /// The text of a file the scaffold's builds wrote, at <paramref name="relativePath"/> from the scaffold directory.
    /// </summary>
    public string ReadFile(string relativePath)
    {
        var path = Path.Combine(Directory, relativePath);
        return File.Exists(path) ? File.ReadAllText(path) : throw new TUnitException($"{relativePath} doesn't exist.");
    }

    /// <summary>
    /// The text of <paramref name="entry"/> in the package <c>dotnet pack</c> produced for the project at
    /// <paramref name="relativePath"/>.
    /// </summary>
    public string ReadPackageFile(string relativePath, string entry)
    {
        var projectDirectory = Path.Combine(Directory, relativePath);
        var nupkg = System.IO.Directory.EnumerateFiles(projectDirectory, "*.nupkg", SearchOption.AllDirectories).SingleOrDefault() ?? throw new TUnitException($"No .nupkg for {relativePath}");
        using var reader = new PackageArchiveReader(nupkg);
        using var text = new StreamReader(reader.GetStream(entry));
        return text.ReadToEnd();
    }

    /// <summary>
    /// Every warning (<c>code: text</c>) the last build, pack or publish of the project at <paramref name="relativePath"/>
    /// logged, read from its binary log.
    /// </summary>
    public IReadOnlyList<string> Warnings(string relativePath) =>
        BinaryLog.ReadBuild(Path.Combine(Directory, relativePath, "msbuild.binlog"))
                 .FindChildrenRecursive<Warning>()
                 .Select(z => $"{z.Code}: {z.Text}")
                 .Distinct(StringComparer.Ordinal)
                 .ToArray();

    /// <summary>
    /// Each of <paramref name="files"/> (paths relative to the scaffold) as a snapshot of its own, named after the file. In an
    /// <c>appsettings.schema.json</c>, the SchemaStore schema Dovetail embeds becomes a placeholder: it is large, and the
    /// Joinery.Dovetail.Build.Tasks tests cover it.
    /// </summary>
    private VerifyTests.Target[] FileTargets(IEnumerable<string> files) =>
        [.. files
           .Select(
                file =>
                {
                    var text = ReadFile(file);
                    if (Path.GetFileName(file) == "appsettings.schema.json"
                     && System.Text.Json.Nodes.JsonNode.Parse(text)?["definitions"] is System.Text.Json.Nodes.JsonObject definitions
                     && definitions.ContainsKey("SchemaStoreAppSettings"))
                    {
                        definitions["SchemaStoreAppSettings"] = "{SchemaStore's appsettings schema}";
                        text = definitions.Root.ToJsonString(new() { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping, });
                    }

                    return new VerifyTests.Target("json", text, Path.GetFileNameWithoutExtension(file));
                }
            )];

    /// <summary>
    /// Packs the project at <paramref name="relativePath"/> (e.g. <c>"lib1"</c>) and registers the
    /// resulting .nupkg with this scaffold's own local NuGet feed, so a project added afterward can
    /// consume it via a genuine <c>&lt;PackageReference&gt;</c> - exercising the "library shipped
    /// via a NuGet feed with its own configuration" path (NuGet's <c>contentFiles</c> restore
    /// convention) rather than the <c>&lt;ProjectReference&gt;</c> transitive-copy path covered by
    /// <see cref="BuildAndEvaluate"/>. The caller is responsible for reading the returned
    /// <see cref="PackageVerificationResult.Version"/> back into the consuming project's
    /// <c>PackageReference</c> item, since a plain <c>dotnet pack</c> with no explicit
    /// <c>&lt;Version&gt;</c> only assigns one once packing actually happens.
    /// </summary>
    public async Task<PackageVerificationResult> PackToLocalFeed(string relativePath)
    {
        var projectDirectory = Path.Combine(Directory, relativePath);
        await BuildAndEvaluate(projectDirectory, "pack");

        var nupkg = System.IO.Directory.EnumerateFiles(projectDirectory, "*.nupkg", SearchOption.AllDirectories).SingleOrDefault() ?? throw new TUnitException($"dotnet pack did not produce a .nupkg for {relativePath}");
        var result = ReadPackage(nupkg);

        // Deliberately NOT PackageRepository.Package() (used in the constructor for the repo's own
        // Dovetail.* packages): that call fabricates a synthetic placeholder package (a stub
        // assembly under a dummy "net452" target and none of the real content files) in the
        // isolated global-packages-folder rather than exposing the genuine .nupkg through a real
        // feed. Fine for packages this scaffold only restores by identity, but wrong here - without
        // a real feed, restore falls through to nuget.org and may silently resolve an unrelated,
        // same-named public package instead (confirmed happening for "lib1"/"lib2" test packages).
        // Register the pack output directory itself as an additional local feed so restore finds
        // and extracts the real .nupkg, contentFiles and all.
        AddLocalPackageSource(Path.GetDirectoryName(nupkg)!);

        return result;
    }

    /// <summary>
    /// Adds <paramref name="folder"/> as an additional <c>&lt;packageSources&gt;</c> entry in this
    /// scaffold's NuGet.Config. Any folder containing loose .nupkg files is a valid NuGet feed on
    /// its own - no index required.
    /// </summary>
    private void AddLocalPackageSource(string folder)
    {
        var nugetConfigPath = System.IO.Directory.EnumerateFiles(Directory, "NuGet.config", SearchOption.TopDirectoryOnly).Single();
        var document = XDocument.Load(nugetConfigPath);
        var packageSources = document.Root!.Element("packageSources")!;
        packageSources.Add(new XElement("add", new XAttribute("key", $"local-{packageSources.Elements("add").Count()}"), new XAttribute("value", folder)));
        document.Save(nugetConfigPath);
    }

    /// <summary>
    /// Reads a package's identity and file listing via <see cref="PackageArchiveReader"/>. The
    /// OPC bookkeeping entries (<c>_rels/</c>, <c>package/services/metadata/</c>,
    /// <c>[Content_Types].xml</c>) are excluded - they're an artifact of the .nupkg being a zip
    /// package, not something <c>Joinery.Dovetail.PackConfiguration.targets</c> controls, so they're not
    /// meaningful test signal here.
    /// </summary>
    private static PackageVerificationResult ReadPackage(string nupkgPath)
    {
        using var reader = new PackageArchiveReader(nupkgPath);
        var identity = reader.GetIdentity();
        var files = reader.GetFiles()
           .Where(
                f => !f.StartsWith("_rels/", StringComparison.OrdinalIgnoreCase)
                    && !f.StartsWith("package/services/metadata/", StringComparison.OrdinalIgnoreCase)
                    && !f.Equals("[Content_Types].xml", StringComparison.OrdinalIgnoreCase)
            )
           .OrderBy(f => f, StringComparer.Ordinal)
           .ToArray();
        return new(identity.Id, identity.Version.ToNormalizedString(), files);
    }

    private async Task<ProjectEvaluationResult> BuildAndEvaluate(string relativePath, string command)
    {
        var psi = CreateHermeticStartInfo($"{command} -bl");
        psi.WorkingDirectory = relativePath;
        using var proc = Process.Start(psi)!;
        var stdout = await proc.StandardOutput.ReadToEndAsync();
        var stderr = await proc.StandardError.ReadToEndAsync();
        await proc.WaitForExitAsync();
        if (proc.ExitCode != 0)
        {
            throw new TUnitException($"dotnet {command} failed for {relativePath}:\n{stdout}\n{stderr}");
        }

        var binlog = Path.Combine(relativePath, "msbuild.binlog");
        var build = BinaryLog.ReadBuild(binlog);
        BuildAnalyzer.AnalyzeBuild(build);
        var projectEvaluation = build.FindChildrenRecursive<ProjectEvaluation>()[0];

        // The generated-source Compile items (DovetailJoint*.g.cs, DovetailHost.*.g.cs,
        // DovetailContextBuilder.g.cs, Dovetail.*Configuration.g.cs, ...) are added by
        // BeforeTargets="CoreCompile" targets at execution time, so they never show up in the
        // evaluation snapshot above - read them straight off disk instead.
        // context.Environment is left out: it's emitted whenever Microsoft.Extensions.Hosting.Abstractions is referenced, which
        // from .NET 11 is every project (it's part of the shared framework), so it would differ between the target frameworks that
        // share one snapshot. HostingHelperTests covers it per target framework instead.
        var objDirectory = Path.Combine(relativePath, "obj");
        var generatedFiles = System.IO.Directory.Exists(objDirectory)
            ? System.IO.Directory.EnumerateFiles(objDirectory, "*.g.cs", SearchOption.AllDirectories)
                    .Select(Path.GetFileName)
                    .Where(z => z != "DovetailEnvironment.DovetailHostingContextExtensions.g.cs")
                    .ToArray()
            : [];

        // Joinery.Dovetail.PackConfiguration.targets renames/copies appsettings.{ext} to
        // $(AssemblyName).{ext} in bin/ via <None Update> metadata against an item the
        // .NET SDK's own default globs add (evaluated before this project's own body) - that
        // never shows up in the evaluation snapshot's Items either, so verify it landed by
        // reading the actual build output instead. When this project has a <ProjectReference>
        // to another Dovetail-configured project, MSBuild's own GetCopyToOutputDirectoryItems
        // walks that graph too, so a host application's own bin/ ends up with every referenced
        // library's renamed config file alongside its own.
        var binDirectory = Path.Combine(relativePath, "bin");
        var outputFiles = ListConfigurationFiles(binDirectory);

        return new(projectEvaluation, generatedFiles!, outputFiles);
    }

    /// <summary>
    /// Runs <c>dotnet publish</c> for the project at <paramref name="hostRelativePath"/> and
    /// verifies which configuration files (renamed by <c>Joinery.Dovetail.PackConfiguration.targets</c>,
    /// including any transitively copied down from <c>ProjectReference</c>d libraries) ended up
    /// in its <c>publish/</c> output directory - publish assembles its own file set from
    /// <c>ResolvedFileToPublish</c> rather than reusing the build's bin/ contents directly, so
    /// this is not guaranteed by <see cref="VerifyProjects"/> passing.
    /// </summary>
    public async Task VerifyPublish(string hostRelativePath, params string[] files)
    {
        var hostDirectory = Path.Combine(Directory, hostRelativePath);
        var psi = CreateHermeticStartInfo("publish -bl");
        psi.WorkingDirectory = hostDirectory;
        using var proc = Process.Start(psi)!;
        var stdout = await proc.StandardOutput.ReadToEndAsync();
        var stderr = await proc.StandardError.ReadToEndAsync();
        await proc.WaitForExitAsync();
        if (proc.ExitCode != 0)
        {
            throw new TUnitException($"dotnet publish failed for {hostRelativePath}:\n{stdout}\n{stderr}");
        }

        var binDirectory = Path.Combine(hostDirectory, "bin");
        var publishDirectory = System.IO.Directory.Exists(binDirectory)
            ? System.IO.Directory.EnumerateDirectories(binDirectory, "publish", SearchOption.AllDirectories).SingleOrDefault()
            : null;
        var publishFiles = ( publishDirectory is null ? [] : ListConfigurationFiles(publishDirectory) )
        .OrderBy(z => z)
        .ToHashSet();

        if (files.Length == 0)
        {
            await Verify(publishFiles, settings: _settings);
            return;
        }

        await Verify(publishFiles, FileTargets(files), settings: _settings);
    }

    /// <summary>
    /// Builds and runs the application at <paramref name="relativePath"/> with <c>dotnet run</c> and returns what it
    /// wrote to standard output, for behaviour that only shows up at run time (e.g. the host type the generated
    /// <c>Imports</c> leaves the context with).
    /// </summary>
    /// <param name="relativePath">The directory of the application.</param>
    /// <param name="arguments">The command line arguments the application is started with.</param>
    /// <param name="workingDirectory">
    ///     The directory (relative to the scaffold) to run from with <c>dotnet run --project</c>, rather than from the application's own
    ///     directory.
    /// </param>
    public async Task<string> Run(string relativePath, string arguments = "", string? workingDirectory = null)
    {
        var run = workingDirectory is null
            ? "run"
            : $"run --project {Path.GetRelativePath(Path.Combine(Directory, workingDirectory), Path.Combine(Directory, relativePath))}";
        var psi = CreateHermeticStartInfo(arguments == "" ? run : $"{run} -- {arguments}");
        psi.WorkingDirectory = Path.Combine(Directory, workingDirectory ?? relativePath);
        // A net10.0 application needs the .NET 10 runtime, which a machine with only the .NET 11 (preview) runtime installed, such as
        // the CI runner, doesn't have. Let it run on the next major runtime, prerelease included.
        psi.Environment["DOTNET_ROLL_FORWARD"] = "Major";
        psi.Environment["DOTNET_ROLL_FORWARD_TO_PRERELEASE"] = "1";
        using var proc = Process.Start(psi)!;
        var stdout = await proc.StandardOutput.ReadToEndAsync();
        var stderr = await proc.StandardError.ReadToEndAsync();
        await proc.WaitForExitAsync();
        return proc.ExitCode == 0 ? stdout : throw new TUnitException($"dotnet run failed for {relativePath}:\n{stdout}\n{stderr}");
    }

    /// <summary>
    /// Runs the file-based app at <paramref name="relativePath"/> (a .cs file added with <see cref="AddFile"/>) with
    /// <c>dotnet run</c> and returns what it wrote to standard output. It runs from the directory of the file, or from
    /// <paramref name="workingDirectory"/> (relative to the project's directory) when one is given.
    /// </summary>
    public async Task<string> RunFile(string relativePath, string? workingDirectory = null)
    {
        var path = Path.Combine(Directory, relativePath);
        var directory = workingDirectory is null ? Path.GetDirectoryName(path)! : Path.Combine(Directory, workingDirectory);
        var psi = CreateHermeticStartInfo($"run {Path.GetRelativePath(directory, path)}");
        psi.WorkingDirectory = directory;
        // As in Run: a net10.0 application may have only the .NET 11 runtime to run on.
        psi.Environment["DOTNET_ROLL_FORWARD"] = "Major";
        psi.Environment["DOTNET_ROLL_FORWARD_TO_PRERELEASE"] = "1";
        using var proc = Process.Start(psi)!;
        var stdout = await proc.StandardOutput.ReadToEndAsync();
        var stderr = await proc.StandardError.ReadToEndAsync();
        await proc.WaitForExitAsync();
        return proc.ExitCode == 0 ? stdout : throw new TUnitException($"dotnet run failed for {relativePath}:\n{stdout}\n{stderr}");
    }

    /// <summary>
    /// Publishes the project at <paramref name="relativePath"/> with <c>dotnet publish</c> (plus <paramref name="arguments"/>, say
    /// <c>-p:PublishAot=true</c>), runs the executable it produced, and returns what that wrote to standard output: for behaviour
    /// that has to hold in the published application, such as under trimming and Native AOT, where nothing is loaded by reflection.
    /// The publish's binary log is left for <see cref="Warnings"/>.
    /// </summary>
    public async Task<string> PublishAndRun(string relativePath, string arguments = "")
    {
        var projectDirectory = Path.Combine(Directory, relativePath);
        await RunDotnet($"publish -bl {arguments}", projectDirectory);

        var executableName = Path.GetFileName(relativePath) + ( OperatingSystem.IsWindows() ? ".exe" : "" );
        var executable = System.IO.Directory.EnumerateFiles(Path.Combine(projectDirectory, "bin"), executableName, SearchOption.AllDirectories)
                               .Single(z => Path.GetFileName(Path.GetDirectoryName(z)) == "publish");
        var psi = new ProcessStartInfo(executable)
        {
            WorkingDirectory = Path.GetDirectoryName(executable)!,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        using var proc = Process.Start(psi)!;
        var stdout = await proc.StandardOutput.ReadToEndAsync();
        var stderr = await proc.StandardError.ReadToEndAsync();
        await proc.WaitForExitAsync();
        return proc.ExitCode == 0 ? stdout : throw new TUnitException($"{executableName} failed for {relativePath}:\n{stdout}\n{stderr}");
    }

    /// <summary>
    /// Runs <c>dotnet build</c> (plus <paramref name="arguments"/>) for the project at <paramref name="relativePath"/> and returns
    /// the build's binary log, for behaviour that only shows across builds (incrementality, stale outputs).
    /// </summary>
    public async Task<Build> BuildProject(string relativePath, string arguments = "")
    {
        var projectDirectory = Path.Combine(Directory, relativePath);
        await RunDotnet($"build -bl {arguments}", projectDirectory);
        return BinaryLog.ReadBuild(Path.Combine(projectDirectory, "msbuild.binlog"));
    }

    /// <summary>
    /// Evaluates (without building) the project at <paramref name="relativePath"/> with
    /// <c>dotnet msbuild -getProperty/-getItem</c> and verifies the requested properties and items, each
    /// item with its own (non well-known) metadata. For projects that can't be built here, e.g. ones that
    /// need a workload the test machine doesn't have: evaluation still runs the SDK's host detection.
    /// <paramref name="includeItem" /> (item type, identity) leaves out items that depend on the machine, such as the
    /// implicit package references an installed workload adds.
    /// </summary>
    public async Task VerifyEvaluation(string relativePath, IReadOnlyList<string> properties, IReadOnlyList<string> items, Func<string, string, bool>? includeItem = null)
    {
        var arguments = string.Join(' ', properties.Select(z => $"-getProperty:{z}").Concat(items.Select(z => $"-getItem:{z}")));
        var psi = CreateHermeticStartInfo($"msbuild {arguments}");
        psi.WorkingDirectory = Path.Combine(Directory, relativePath);
        using var proc = Process.Start(psi)!;
        var stdout = await proc.StandardOutput.ReadToEndAsync();
        var stderr = await proc.StandardError.ReadToEndAsync();
        await proc.WaitForExitAsync();
        if (proc.ExitCode != 0)
        {
            throw new TUnitException($"dotnet msbuild evaluation failed for {relativePath}:\n{stdout}\n{stderr}");
        }

        using var document = System.Text.Json.JsonDocument.Parse(stdout);
        var root = document.RootElement;
        var evaluatedProperties = properties.ToDictionary(z => z, z => root.GetProperty("Properties").GetProperty(z).GetString());
        var evaluatedItems = items.ToDictionary(
            z => z,
            z => root.GetProperty("Items").TryGetProperty(z, out var values)
                ? values.EnumerateArray()
                   .Where(item => includeItem?.Invoke(z, item.GetProperty("Identity").GetString()!) ?? true)
                   .OrderBy(item => item.GetProperty("Identity").GetString(), StringComparer.Ordinal)
                   .ToDictionary(
                        item => item.GetProperty("Identity").GetString()!,
                        item => item.EnumerateObject()
                           .Where(metadata => !WellKnownItemMetadata.Contains(metadata.Name) && metadata.Value.GetString() is { Length: > 0, })
                           .OrderBy(metadata => metadata.Name, StringComparer.Ordinal)
                           .ToDictionary(metadata => metadata.Name, metadata => metadata.Value.GetString())
                    )
                : []
        );

        await Verify(new { Properties = evaluatedProperties, Items = evaluatedItems }, settings: _settings);
    }

    /// <summary>
    /// Restores the project at <paramref name="relativePath"/>, then returns the identities of its evaluated
    /// <paramref name="itemType"/> items. For items with no metadata of their own (e.g. <c>Using</c>), which
    /// <see cref="VerifyEvaluation"/> can't show - Verify drops their empty metadata - and for results that come from a
    /// package's own props/targets, which are only imported once restore has generated nuget.g.props/targets.
    /// </summary>
    public async Task<IReadOnlyList<string>> EvaluateItemIdentities(string relativePath, string itemType) =>
        ( await EvaluateItems(relativePath, itemType) ).Select(z => z["Identity"]).ToArray();

    /// <summary>
    /// Like <see cref="EvaluateItemIdentities"/>, but returns every item with its metadata (<c>Identity</c> included), and runs
    /// <c>dotnet msbuild</c> with <paramref name="msbuildArguments"/> (say <c>-t:ResolveAssemblyReferences</c>, to see the items
    /// targets add, or <c>-p:Name=value</c>).
    /// </summary>
    public async Task<IReadOnlyList<IReadOnlyDictionary<string, string>>> EvaluateItems(string relativePath, string itemType, string msbuildArguments = "")
    {
        var projectDirectory = Path.Combine(Directory, relativePath);
        // Restored separately: `dotnet msbuild -restore` combined with -getItem doesn't restore at all.
        await RunDotnet("restore", projectDirectory);
        var stdout = await RunDotnet($"msbuild {msbuildArguments} -getItem:{itemType}", projectDirectory);

        using var document = System.Text.Json.JsonDocument.Parse(stdout);
        return document.RootElement.GetProperty("Items").TryGetProperty(itemType, out var values)
            ? values.EnumerateArray()
               .Select(
                    item => (IReadOnlyDictionary<string, string>)item.EnumerateObject()
                       .ToDictionary(metadata => metadata.Name, metadata => metadata.Value.GetString() ?? "")
                )
               .ToArray()
            : [];
    }

    /// <summary>
    /// Restores the project at <paramref name="relativePath"/>, either a project directory or a file-based app's <c>.cs</c> file, runs
    /// <c>dotnet msbuild</c> (<c>dotnet build</c> for a file-based app, which <c>dotnet msbuild</c> can't open) with
    /// <paramref name="msbuildArguments"/> on it, and returns the JSON that <c>-getProperty</c>/<c>-getItem</c> printed. Ask for at least two
    /// properties, or a property and an item: MSBuild prints a single property as plain text.
    /// </summary>
    public async Task<System.Text.Json.JsonElement> Evaluate(string relativePath, string msbuildArguments)
    {
        var path = Path.Combine(Directory, relativePath);
        string stdout;
        if (path.EndsWith(".cs", StringComparison.Ordinal))
        {
            var directory = Path.GetDirectoryName(path)!;
            var file = Path.GetFileName(path);
            await RunDotnet($"restore {file}", directory);
            stdout = await RunDotnet($"build {file} {msbuildArguments}", directory);
        }
        else
        {
            await RunDotnet("restore", path);
            stdout = await RunDotnet($"msbuild {msbuildArguments}", path);
        }

        // Warnings (say, about a missing .gitignore entry) can precede the JSON.
        using var document = System.Text.Json.JsonDocument.Parse(stdout[stdout.IndexOf('{', StringComparison.Ordinal)..]);
        return document.RootElement.Clone();
    }

    /// <summary>
    /// Runs <c>dotnet</c> with <paramref name="arguments"/> from <paramref name="relativePath"/> (relative to the scaffold, the scaffold
    /// itself by default) and returns its exit code and output without failing on a non-zero exit code, for commands that are expected
    /// to fail (say, a restore that reports an error) and for running several commands at once.
    /// </summary>
    public async Task<DotnetResult> Dotnet(string arguments, string relativePath = "")
    {
        var psi = CreateHermeticStartInfo(arguments);
        psi.WorkingDirectory = Path.Combine(Directory, relativePath);
        using var proc = Process.Start(psi)!;
        // Both streams at once: a process that fills one while nobody reads it blocks.
        var stdout = proc.StandardOutput.ReadToEndAsync();
        var stderr = proc.StandardError.ReadToEndAsync();
        await proc.WaitForExitAsync();
        return new(proc.ExitCode, await stdout + await stderr);
    }

    private async Task<string> RunDotnet(string arguments, string workingDirectory)
    {
        var psi = CreateHermeticStartInfo(arguments);
        psi.WorkingDirectory = workingDirectory;
        using var proc = Process.Start(psi)!;
        var stdout = await proc.StandardOutput.ReadToEndAsync();
        var stderr = await proc.StandardError.ReadToEndAsync();
        await proc.WaitForExitAsync();
        return proc.ExitCode == 0
            ? stdout
            : throw new TUnitException($"dotnet {arguments} failed for {workingDirectory}:\n{stdout}\n{stderr}");
    }

    private static readonly HashSet<string> WellKnownItemMetadata =
    [
        "Identity", "FullPath", "RootDir", "Filename", "Extension", "RelativeDir", "Directory", "RecursiveDir", "ModifiedTime", "CreatedTime",
        "AccessedTime", "DefiningProjectFullPath", "DefiningProjectDirectory", "DefiningProjectName", "DefiningProjectExtension",
    ];

    /// <summary>
    /// Builds the project at <paramref name="relativePath"/> and verifies where its configuration
    /// files ended up: the ones copied to <c>bin/</c>, and the manifest resources
    /// <c>Joinery.Dovetail.PackConfiguration.targets</c> embedded into the built assembly (read with
    /// <see cref="System.Reflection.Metadata.MetadataReader"/>, so the assembly is never loaded).
    /// </summary>
    public async Task VerifyEmbeddedConfiguration(string relativePath)
    {
        var projectDirectory = Path.Combine(Directory, relativePath);
        var result = await BuildAndEvaluate(projectDirectory, "build");

        var assemblyPath = System.IO.Directory.EnumerateFiles(Path.Combine(projectDirectory, "bin"), $"{Path.GetFileName(relativePath)}.dll", SearchOption.AllDirectories).Single();
        using var stream = File.OpenRead(assemblyPath);
        using var peReader = new System.Reflection.PortableExecutable.PEReader(stream);
        var metadata = System.Reflection.Metadata.PEReaderExtensions.GetMetadataReader(peReader);
        var embeddedResources = metadata.ManifestResources
           .Select(handle => metadata.GetString(metadata.GetManifestResource(handle).Name))
           .OrderBy(z => z, StringComparer.Ordinal)
           .ToArray();

        var outputFiles = result.OutputFiles.OrderBy(z => z, StringComparer.Ordinal).ToArray();
        await Verify(new { OutputFiles = outputFiles, EmbeddedResources = embeddedResources }, settings: _settings);
    }

    /// <summary>
    /// Builds the project at <paramref name="relativePath"/> and verifies the warnings Dovetail's own targets raised (text
    /// starting with <c>Dovetail</c>), so unrelated SDK or NuGet audit warnings can't make the snapshot machine-dependent.
    /// Restore and build both run the SDK's targets, so the same warning can be logged twice; each is listed once.
    /// </summary>
    public async Task VerifyBuildWarnings(string relativePath)
    {
        var projectDirectory = Path.Combine(Directory, relativePath);
        await BuildAndEvaluate(projectDirectory, "build");

        var build = BinaryLog.ReadBuild(Path.Combine(projectDirectory, "msbuild.binlog"));
        var warnings = build.FindChildrenRecursive<Warning>()
           .Select(z => z.Text)
           .Where(z => z.StartsWith("Dovetail", StringComparison.Ordinal))
           .Distinct(StringComparer.Ordinal)
           .OrderBy(z => z, StringComparer.Ordinal)
           .ToArray();

        await Verify(new { Warnings = warnings }, settings: _settings);
    }

    /// <summary>
    /// Lists the config-shaped filenames (json/yaml/yml/toml) under <paramref name="directory"/>,
    /// excluding the .NET SDK's own generated *.deps.json/*.runtimeconfig.json/
    /// *.staticwebassets.endpoints.json - those share the same extensions but aren't anything
    /// <c>Joinery.Dovetail.PackConfiguration.targets</c> produced.
    /// </summary>
    private static IReadOnlyList<string> ListConfigurationFiles(string directory) =>
        System.IO.Directory.Exists(directory)
            ? System.IO.Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories)
                 .Select(z => Path.GetFileName(z))
                 .Where(z => z.EndsWith(".json", StringComparison.OrdinalIgnoreCase)
                      || z.EndsWith(".yaml", StringComparison.OrdinalIgnoreCase)
                      || z.EndsWith(".yml", StringComparison.OrdinalIgnoreCase)
                      || z.EndsWith(".toml", StringComparison.OrdinalIgnoreCase))
                 .Where(z => !z.EndsWith(".deps.json", StringComparison.OrdinalIgnoreCase)
                      && !z.EndsWith(".runtimeconfig.json", StringComparison.OrdinalIgnoreCase)
                      && !z.EndsWith(".staticwebassets.endpoints.json", StringComparison.OrdinalIgnoreCase))
                 .ToArray()
            : [];

    /// <summary>
    /// Like <see cref="CreateDotnetStartInfo"/>, but only strips CI-detection env vars so the
    /// scaffolded build's evaluated properties (e.g. <c>ContinuousIntegrationBuild</c>) don't
    /// differ between a local run and a CI runner. Deliberately leaves MSBuildSDKsPath/
    /// TESTINGPLATFORM_UI_LANGUAGE untouched: stripping those breaks apphost/SDK resolution for
    /// real (non-evaluation-only) builds on at least one dev machine.
    /// </summary>
    private ProcessStartInfo CreateHermeticStartInfo(string arguments)
    {
        var psi = new ProcessStartInfo("dotnet", arguments)
        {
            WorkingDirectory = Directory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        psi.Environment["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1";
        // Keep scaffolded builds hermetic: CI env vars would flip ContinuousIntegrationBuild
        // (warnings-as-errors, coverage) and make results differ between local and CI runs.
        psi.Environment.Remove("GITHUB_ACTIONS");
        psi.Environment.Remove("CI");
        psi.Environment.Remove("TF_BUILD");
        psi.Environment.Remove("GITLAB_CI");
        psi.Environment.Remove("APPVEYOR");
        psi.Environment.Remove("TEAMCITY_VERSION");
        // MSBuild.ProjectCreation/MSBuild.StructuredLogger.Utils load MSBuild in-proc for this
        // test *process*, which pins MSBuildSDKsPath/MSBUILD_EXE_PATH/MSBuildExtensionsPath to
        // that in-proc toolset for its own use - and Process.Start copies the parent environment
        // by default, so a spawned `dotnet build` inherits that pin too. When it disagrees with
        // the SDK global.json resolves for the scaffolded project (observed on this machine:
        // in-proc pin said 10.0.301, global.json rolled forward to an installed 11.0 preview),
        // ProjectReference builds intermittently fail with CS0006 (stale/half-built reference
        // assemblies) since two different toolset versions end up evaluating the project graph.
        // Stripping them lets the spawned process resolve its own SDK independently.
        psi.Environment.Remove("MSBuildSDKsPath");
        psi.Environment.Remove("MSBUILD_EXE_PATH");
        psi.Environment.Remove("MSBuildExtensionsPath");
        psi.Environment.Remove("MSBuildLoadMicrosoftTargetsReadOnly");
        return psi;
    }

    private static string ScrubTargetFramework(string line) => System.Text.RegularExpressions.Regex.Replace(line, @"\bnet1[01]\.0\b", "{TargetFramework}");

    public void Dispose()
    {
        try
        {
            System.IO.Directory.Delete(Directory, recursive: true);
        }
        catch (IOException)
        {
            // Best effort cleanup; temp directory reaping will handle stragglers.
        }
    }
}

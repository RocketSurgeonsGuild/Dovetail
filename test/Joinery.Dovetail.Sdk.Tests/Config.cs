using System.Collections.Frozen;
using System.Reflection;
using System.Xml.Linq;
using DiffEngine;
using Microsoft.Build.Logging.StructuredLogger;
using Microsoft.Build.Utilities.ProjectCreation;

// The tests run in parallel: each one scaffolds its own temp folder and builds it out of process. The
// projects they create in-proc share MSBuild.ProjectCreation's global ProjectRootElementCache, so a
// project must be created without a path (ProjectCreator.Create()) and get its real path from
// SdkTestProject.AddProject: two tests creating the same relative path (e.g. "Directory.Build.props")
// share a cache entry, and renaming it on save throws KeyNotFoundException in the other test.
// Every test runs one `dotnet` build at a time, which uses several cores itself; one test per core
// keeps a CI runner from being swamped.
[assembly: ParallelLimiter<Joinery.Dovetail.Sdk.Tests.OneTestPerProcessor>]

namespace Joinery.Dovetail.Sdk.Tests;

public sealed class OneTestPerProcessor : TUnit.Core.Interfaces.IParallelLimit
{
    public int Limit => Environment.ProcessorCount;
}

/// <summary>
/// Pairs a build's <see cref="ProjectEvaluation"/> (evaluation-time snapshot: properties, static
/// items, imports) with two sets of filenames <see cref="SdkTestProject"/> reads straight off disk
/// after a successful build, because neither is visible in the evaluation snapshot itself:
/// <list type="bullet">
/// <item><see cref="GeneratedFiles"/> - the <c>*.g.cs</c> Compile items the SDK's targets wrote to
/// <c>obj/</c>, added by <c>BeforeTargets="CoreCompile"</c> targets at execution time.</item>
/// <item><see cref="OutputFiles"/> - the renamed/copied config files (e.g. <c>appsettings.yaml</c>
/// -&gt; <c>{ProjectName}.yaml</c>) that <c>Joinery.Dovetail.PackConfiguration.targets</c> copies to
/// <c>bin/</c>. That rename is driven by <c>&lt;None Update="..."&gt;</c> metadata against items the
/// .NET SDK's own default item globs (evaluated in <c>Microsoft.NET.Sdk.DefaultItems.props</c>,
/// before this project's own evaluation) add - MSBuild.StructuredLogger's evaluation-time Items
/// snapshot only records items added by the project's own body/imports, so those never show up
/// there even though the rename/copy genuinely happens (verified independently via
/// <c>dotnet build -getItem:None</c>).</item>
/// </list>
/// </summary>
internal sealed record ProjectEvaluationResult(ProjectEvaluation Evaluation, IReadOnlyList<string> GeneratedFiles, IReadOnlyList<string> OutputFiles);

internal static class Config
{
    [Before(HookType.Assembly)]
    public static void Setup(AssemblyHookContext context)
    {
        MSBuildAssemblyResolver.Register();
        VerifierSettings.InitializePlugins();

        DiffRunner.Disabled = true;
        VerifierSettings.AddExtraSettings(z => z.Converters.Add(new ProjectEvaluationSerializer()));
    }

    public static string TUnitVersion => field ??= typeof(TestAttribute).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion.Split('+')[0];

    private class ProjectEvaluationSerializer : WriteOnlyJsonConverter<ProjectEvaluationResult>
    {
        // The versions of the non-Dovetail packages the SDK adds to file-based apps, written into its Packages.props from
        // Directory.Packages.props when it is packed: placeholders, so a dependency update doesn't rewrite every snapshot.
        private static readonly FrozenDictionary<string, string> ExternalPackageVersionPlaceholders = new Dictionary<string, string>
        {
            ["DovetailMicrosoftExtensionsHostingVersion"] = "{microsoft-extensions-hosting-version}",
            ["DovetailOpenTelemetryExtensionsHostingVersion"] = "{opentelemetry-extensions-hosting-version}",
            // The Functions SDK Joinery.Dovetail.Sdk.Azure.Functions imports, likewise.
            ["DovetailAzureFunctionsSdkVersion"] = "{azure-functions-sdk-version}",
            ["_DovetailMirrorAzureFunctionsSdkVersion"] = "{azure-functions-sdk-version}",
            // Azure.Functions.Sdk writes its own version too (Azure.Functions.Sdk.Version.props).
            ["AzureFunctionsSdkVersion"] = "{azure-functions-sdk-version}",
            // The isolated worker the Functions SDK adds, written into its Packages.props the same way.
            ["DovetailAzureFunctionsWorkerVersion"] = "{azure-functions-worker-version}",
            // The ModularPipelines Joinery.Dovetail.Sdk.ModularPipelines adds, written into its Packages.props the same way.
            ["DovetailModularPipelinesVersion"] = "{modularpipelines-version}",
        }.ToFrozenDictionary();

        private static readonly IReadOnlyCollection<string> PropertiesToWrite =
        [
            nameof(ProjectEvaluation.Configuration),
            nameof(ProjectEvaluation.Platform),
            nameof(ProjectEvaluation.TargetFramework),
        ];

        public override void Write(VerifyJsonWriter writer, ProjectEvaluationResult result)
        {
            var value = result.Evaluation;
            writer.WriteStartObject();
            writer.WritePropertyName("Name");
            writer.WriteValue(value.ShortenedName);
            foreach (var item in PropertiesToWrite)
            {
                writer.WritePropertyName(item);
                writer.WriteValue(value.GetType().GetProperty(item)?.GetValue(value));
            }

            writer.WritePropertyName("Properties");
            writer.WriteStartObject();
            foreach (var property in value.GetProperties()
                         .Where(z => AllPropertyNames.Contains(z.Key))
                         .OrderBy(z => z.Key)
                    )
            {
                if (property.Key.StartsWith("RsgSdk_") && property.Key.EndsWith("_Version"))
                {
                    continue;
                }

                // The SDKs' own pins, which their Packages.props carry next to the Dovetail*Version properties a project can set: the
                // per-target-framework ones of Joinery.Dovetail.Sdk (the version a project gets is the DovetailMicrosoftExtensionsHostingVersion,
                // or DovetailOpenTelemetryExtensionsHostingVersion, chosen from them), and the ones DovetailEnableCentralPackageVersions
                // reads (_DovetailSdkConsoleAppFrameworkVersion and the rest), which are the defaults of those properties.
                if (property.Key.StartsWith("_DovetailSdk", StringComparison.Ordinal) && property.Key.EndsWith("Version", StringComparison.Ordinal))
                {
                    continue;
                }

                // Where DovetailEnableCentralPackageVersions (on by default) looked for Dovetail.Packages.props: every project evaluates the
                // search, and CentralPackageVersionsTests covers what it finds.
                if (property.Key.StartsWith("_DovetailPackagesProps", StringComparison.Ordinal)
                 || property.Key.StartsWith("_DovetailGit", StringComparison.Ordinal)
                 || property.Key == "_DovetailRepositoryRoot")
                {
                    continue;
                }

                writer.WritePropertyName(property.Key);
                writer.WriteValue(ExternalPackageVersionPlaceholders.TryGetValue(property.Key, out var placeholder) ? placeholder : property.Value);
            }

            writer.WriteEndObject();

            WriteAdditionalFiles(writer, value, "AdditionalFiles");
            WriteItems(writer, value, "PackageReference");
            WriteItems(writer, value, "DovetailJoint");
            WriteItems(writer, value, "DovetailHost");
            WriteUsings(writer, value, "Using");
            WriteImports(writer, value, "Imports");

            writer.WritePropertyName("GeneratedFiles");
            writer.WriteStartArray();
            foreach (var fileName in result.GeneratedFiles.OrderBy(z => z, StringComparer.Ordinal))
            {
                writer.WriteValue(fileName);
            }
            writer.WriteEndArray();

            writer.WritePropertyName("OutputFiles");
            writer.WriteStartArray();
            foreach (var fileName in result.OutputFiles.OrderBy(z => z, StringComparer.Ordinal))
            {
                writer.WriteValue(fileName);
            }
            writer.WriteEndArray();

            writer.WriteEndObject();
        }

        private static void WriteAdditionalFiles(VerifyJsonWriter writer, ProjectEvaluation project, string name)
        {
            writer.WritePropertyName(name);
            writer.WriteStartArray();
            foreach (var item in GetItemGroup(project, name).OrderBy(z => z.Name))
            {
                writer.WriteStartObject();
                writer.WritePropertyName("Name");
                writer.WriteValue(item.Name);
                foreach (var value in GetSortedMetadata(item))
                {
                    // MSBuild synthesizes %(Link) for out-of-cone items based on a string-prefix
                    // comparison between the item's full path and the project directory; macOS's
                    // /var,/tmp -> /private/var,/private/tmp symlink makes that comparison behave
                    // differently than on Linux, so the same evaluation yields Link on one platform
                    // and not the other. Not meaningful test signal - skip it.
                    if (value.Name == "Link")
                    {
                        continue;
                    }

                    if (value.Name == "Version")
                    {
                        continue;
                    }

                    writer.WritePropertyName(value.Name);
                    writer.WriteValue(value.Value);
                }

                writer.WriteEndObject();
            }

            writer.WriteEndArray();
        }

        private static void WriteImports(VerifyJsonWriter writer, ProjectEvaluation project, string name)
        {
            var (imports, noImports) = GetImportGroup(project);
            writer.WritePropertyName("Imports");

            writer.WriteStartArray();
            foreach (var item in imports)
            {
                writer.WriteValue(item.ProjectFilePath);
            }

            writer.WriteEndArray();

            writer.WritePropertyName("NoImports");
            writer.WriteStartArray();
            foreach (var item in noImports.GroupBy(z => z.ProjectFilePath))
            {
                writer.WriteStartObject();
                writer.WritePropertyName("ProjectFilePath");
                writer.WriteValue(item.Key);
                writer.WritePropertyName("Imports");
                writer.WriteStartArray();
                foreach (var value in item)
                {
                    writer.WriteStartObject();
                    writer.WritePropertyName("Path");
                    writer.WriteValue(value.Text);
                    writer.WritePropertyName("Reason");
                    writer.WriteValue(value.Reason);
                    writer.WriteEndObject();
                }
                writer.WriteEndArray();
                writer.WriteEndObject();
            }
            writer.WriteEndArray();
        }

        private static void WriteUsings(VerifyJsonWriter writer, ProjectEvaluation project, string name)
        {
            writer.WritePropertyName(name);
            writer.WriteStartArray();
            foreach (var item in GetItemGroup(project, name).OrderBy(z => z.Name))
            {
                writer.WriteValue(item.Name);
            }
            writer.WriteEndArray();
        }

        private static void WriteItems(VerifyJsonWriter writer, ProjectEvaluation project, string name)
        {
            writer.WritePropertyName(name);
            writer.WriteStartObject();
            foreach (var item in GetItemGroup(project, name).OrderBy(z => z.Name))
            {
                writer.WritePropertyName(item.Name);
                writer.WriteStartObject();
                foreach (var value in GetSortedMetadata(item))
                {
                    // MSBuild synthesizes %(Link) for out-of-cone items based on a string-prefix
                    // comparison between the item's full path and the project directory; macOS's
                    // /var,/tmp -> /private/var,/private/tmp symlink makes that comparison behave
                    // differently than on Linux, so the same evaluation yields Link on one platform
                    // and not the other. Not meaningful test signal - skip it.
                    if (value.Name is "Link" or "Version")
                    {
                        continue;
                    }

                    writer.WritePropertyName(value.Name);
                    writer.WriteValue(value.Value);
                }

                writer.WriteEndObject();
            }

            writer.WriteEndObject();
        }
    }

    // Sorted here rather than in the loops that write each item: ZA0601 flags a LINQ call inside a loop.
    private static IEnumerable<Metadata> GetSortedMetadata(Item item) => item.Children.OfType<Metadata>().OrderBy(z => z.Name);

    private static IEnumerable<Item> GetItemGroup(ProjectEvaluation project, string name)
    {
        var items = project.Children.OfType<Folder>().Single(z => z.Name == "Items");
        return items.Children.OfType<AddItem>().SingleOrDefault(z => z.Name == name)?.Children.OfType<Item>() ?? [];
    }

    private static (IEnumerable<Import>, IEnumerable<NoImport>) GetImportGroup(ProjectEvaluation project)
    {
        var dotnetRoot = project.GetProperties()["DOTNET_ROOT"];
        var items = project.Children.OfType<TimedNode>().Single(z => z.Name == "Imports");
        var allImports = items.Children
            .Expand(z => z is TreeNode tn ? tn.Children : [])
            .ToArray();
        // The imports of DovetailEnableCentralPackageVersions (see WithoutCentralPackageVersionsFiles), by them or of them, go before
        // anything is picked, so each file's first import is the one it had before the feature.
        return (
            allImports.OfType<Import>()
                      .Where(z => !IsCentralPackageVersionsFile(z.ProjectFilePath) && !IsCentralPackageVersionsFile(z.ImportedProjectFilePath) && !IsCentralPackageVersionsFile(z.Text))
                      .DistinctBy(z => z.ProjectFilePath)
                      .Where(z => !z.ProjectFilePath.StartsWith(dotnetRoot))
                      .OrderBy(z => z.Text),
            allImports.OfType<NoImport>()
                      .Where(z => !IsCentralPackageVersionsFile(z.ProjectFilePath) && !IsCentralPackageVersionsFile(z.Text))
                      .DistinctBy(z => z.ProjectFilePath)
                      .Where(z => !z.ProjectFilePath.StartsWith(dotnetRoot))
                      .OrderBy(z => z.Text)
        );
    }

    /// <summary>
    /// The files of DovetailEnableCentralPackageVersions (<c>Joinery.Dovetail.PackageVersions.*</c>), which every Dovetail SDK imports (or
    /// registers, see <see cref="AllPropertyNames"/>) whether the flag is on or not. With it off they do nothing; the feature's own tests
    /// (CentralPackageVersionsTests) cover them.
    /// </summary>
    private static bool IsCentralPackageVersionsFile(string? path) =>
        path?.Contains("Joinery.Dovetail.PackageVersions.", StringComparison.Ordinal) == true;

    public static FrozenSet<string> AllPropertyNames => field ??= Directory.EnumerateFiles(Path.Combine(RootDirectory, "src"), "*.props", SearchOption.AllDirectories)
        .Concat(Directory.EnumerateFiles(Path.Combine(RootDirectory, "src"), "*.targets", SearchOption.AllDirectories))
        // How the SDK packages themselves are built and packed, which no consumer imports.
        .Where(z => Path.GetDirectoryName(z) != Path.Combine(RootDirectory, "src", "Sdks"))
        .SelectMany(z => XDocument.Parse(File.ReadAllText(z)).Document!.Descendants("PropertyGroup")
            .SelectMany(z => z.Elements().Select(e => e.Name.LocalName))
            .Distinct()
        )
        // Joinery.Dovetail.Sdk.Console defaults OutputType to Exe, which would otherwise list the property in every snapshot.
        .Where(z => z != "OutputType")
        // The Dovetail SDKs append the files of DovetailEnableCentralPackageVersions to these .NET SDK properties, flag or no flag (see
        // IsCentralPackageVersionsFile); listed, every snapshot would show the .NET SDK's own value of them.
        .Where(z => z is not "CustomAfterDirectoryBuildProps" and not "CustomAfterMicrosoftCommonCrossTargetingTargets")
        .ToFrozenSet();

    public static string RootDirectory => field ??= FindRootDirectory();

    /// <summary>
    /// The .NET SDK the repo builds with, pinned in <c>.config/mise.toml</c> (the first <c>dotnet</c> tool entry), so
    /// scaffolded projects use the same SDK instead of whatever is newest on the machine.
    /// </summary>
    public static string DotnetSdkVersion => field ??= System.Text.RegularExpressions.Regex.Match(
                                                 File.ReadAllText(Path.Combine(RootDirectory, ".config", "mise.toml")),
                                                 // Whitespace and comment lines may sit between the list and its first entry.
                                                 @"dotnet = \[(?:\s|#[^\n]*)*\{ version = ""(?<version>[^""]+)"""
                                             ) is { Success: true, } match
        ? match.Groups["version"].Value
        : throw new InvalidOperationException("No dotnet SDK version found in .config/mise.toml.");

    public static string NugetArtifactsDirectory => field ??= Path.Combine(FindRootDirectory(), "artifacts", "nuget-local");

    /// <summary>
    /// Resolves the version a Dovetail package was just packed with (see
    /// <c>PackDovetailSourcePackages</c> in Joinery.Dovetail.Sdk.Tests.csproj, which repacks every src/*.csproj
    /// before each build), for use as an explicit <c>Version</c> on a <see cref="ProjectCreator"/>
    /// PackageReference item - scaffolded consumer projects have no central package management, so
    /// NuGet needs one.
    /// </summary>
    public static string DovetailPackageVersion(string packageId)
    {
        var prefix = packageId + ".";
        var match = Directory.EnumerateFiles(NugetArtifactsDirectory, $"{packageId}.*.nupkg")
            .Select(Path.GetFileName)
            .Where(f => f!.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && char.IsDigit(f[prefix.Length]))
            .OrderByDescending(f => f, StringComparer.Ordinal)
            .FirstOrDefault();
        return match is null
            ? throw new InvalidOperationException($"No packed nupkg found for '{packageId}' in {NugetArtifactsDirectory}.")
            : match[prefix.Length..^".nupkg".Length];
    }

    /// <summary>
    /// The Optionary version Directory.Packages.props pins: Dovetail doesn't depend on Optionary, so scaffolded applications that use
    /// it reference this version themselves, the one the rest of the repository builds against.
    /// </summary>
    public static string OptionaryVersion => field ??= CentralPackageVersion("Optionary", "net10.0");

    /// <summary>
    /// Resolves the version pinned for a package in the solution's central
    /// <c>Directory.Packages.props</c>, so scaffolded consumer projects that reference e.g.
    /// <c>Microsoft.Extensions.Logging</c> stay in sync with the solution's pin instead of a value
    /// hardcoded in the test. Packages split per release train sit in two item groups conditioned on
    /// net11.0 compatibility; <paramref name="targetFramework" /> picks the matching one.
    /// </summary>
    public static string CentralPackageVersion(string packageId, string targetFramework)
    {
        var path = Path.Combine(RootDirectory, "Directory.Packages.props");
        var isNet11OrGreater = Version.Parse(targetFramework["net".Length..]).Major >= 11;
        var version = XDocument.Load(path)
           .Descendants("PackageVersion")
           .Where(e => string.Equals(e.Attribute("Include")?.Value, packageId, StringComparison.OrdinalIgnoreCase))
           .FirstOrDefault(
                e => e.Parent?.Attribute("Condition")?.Value is not { } condition
                 || !condition.Contains("IsTargetFrameworkCompatible", StringComparison.Ordinal)
                 || condition.TrimStart().StartsWith('!') != isNet11OrGreater
            )
          ?.Attribute("Version")
          ?.Value;
        return version ?? throw new InvalidOperationException($"No PackageVersion entry found for '{packageId}' in {path}.");
    }

    private static string FindRootDirectory()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (Directory.Exists(Path.Combine(directory.FullName, "artifacts")))
            {
                return directory.FullName;
            }
        }

        throw new InvalidOperationException("Could not locate the repo root directory. This test must be run from within the repo.");
    }
}

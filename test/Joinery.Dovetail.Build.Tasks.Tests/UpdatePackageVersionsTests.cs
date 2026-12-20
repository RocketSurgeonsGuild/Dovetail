using Microsoft.Build.Framework;
using Microsoft.Build.Utilities;
using Task = System.Threading.Tasks.Task;

namespace Joinery.Dovetail.Build.Tasks.Tests;

/// <summary>
///     <see cref="UpdatePackageVersions" /> run on journal lines, as the restore's leader and the build's check run it.
///     CentralPackageVersionsTests in Joinery.Dovetail.Sdk.Tests covers the targets around it in real restores.
/// </summary>
public sealed class UpdatePackageVersionsTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("dovetail-packages-").FullName;

    private string FilePath => Path.Combine(_directory, "Dovetail.Packages.props");

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    [Test]
    public async Task MissingEntry_IsAddedAtThePin_InANewFile()
    {
        var task = Run(["manageable|Some.Package", "pin|Some.Package||1.2.3", "required|Some.Package|net10.0|1.2.3", "missing|Some.Package|net10.0"]);

        await Verify(Result(task));
    }

    [Test]
    public async Task VersionBelowThePin_IsRaised_AndOneAboveIt_IsNeverLowered()
    {
        Write(
            """
            <Project>
              <!-- kept -->
              <ItemGroup>
                <PackageVersion Include="Above" Version="9.0.0" />
                <PackageVersion Include="Below" Version="1.0.0" />
              </ItemGroup>
            </Project>
            """
        );

        var task = Run(["required|Above|net10.0|2.0.0", "required|Below|net10.0|2.0.0", "below|Below|net10.0"]);

        await Verify(Result(task));
    }

    [Test]
    public async Task PackagePerTargetFramework_GetsAnEntryUnderEachCondition()
    {
        var task = Run(
            [
                .. TwoPins,
                "required|Some.Package|net10.0|10.0.1",
                "missing|Some.Package|net10.0",
                "required|Some.Package|net11.0|11.0.1",
                "missing|Some.Package|net11.0",
            ]
        );

        await Verify(Result(task));
    }

    [Test]
    public async Task PruneCandidate_NoProjectNeeds_IsRemoved_AndOneAProjectKeeps_Stays()
    {
        Write(
            """
            <Project>
              <ItemGroup>
                <PackageVersion Include="Kept" Version="1.0.0" />
                <PackageVersion Include="Unused" Version="1.0.0" />
              </ItemGroup>
            </Project>
            """
        );

        var task = Run(["manageable|Kept", "manageable|Unused", "keep|Kept|net10.0"], pruneCandidates: ["Kept|", "Unused|"]);

        await Verify(Result(task));
    }

    [Test]
    public async Task PruneCandidates_StayWhenTheCoverageOfTheOtherProjectsIsIncomplete()
    {
        Write(
            """
            <Project>
              <ItemGroup>
                <PackageVersion Include="Unused" Version="1.0.0" />
              </ItemGroup>
            </Project>
            """
        );

        var task = Run(["manageable|Unused"], pruneCandidates: ["Unused|"], coverageFile: Path.Combine(_directory, "missing-coverage.txt"));

        await Verify(Result(task));
    }

    [Test]
    public async Task NothingToDo_WritesNoFile()
    {
        var task = Run(["manageable|Some.Package", "pin|Some.Package||1.2.3", "required|Some.Package|net10.0|1.2.3"]);

        await Verify(Result(task));
    }

    [Test]
    public async Task PinForALaterTargetFramework_GetsARangeOfItsOwn_BetweenTheOthers()
    {
        var task = Run(
            [
                .. ThreePins,
                "required|Some.Package|net8.0|10.0.1",
                "missing|Some.Package|net8.0",
                "required|Some.Package|net11.0|11.0.1",
                "missing|Some.Package|net11.0",
                "required|Some.Package|net12.0-windows|12.0.0",
                "missing|Some.Package|net12.0-windows",
                "required|Some.Package|net13.0|12.0.0",
                "missing|Some.Package|net13.0",
            ]
        );

        await Verify(Result(task));
    }

    [Test]
    public async Task PackageThatGainsAPinForALaterTargetFramework_HasItsEntriesMovedToTheNewRanges()
    {
        // As the two pins left it; the version of the entry for net11.0 and later was raised by hand since.
        Write(
            """
            <Project>
              <ItemGroup Condition="!$([MSBuild]::IsTargetFrameworkCompatible('$(TargetFramework)', 'net11.0'))">
                <PackageVersion Include="Some.Package" Version="10.0.1" />
              </ItemGroup>
              <ItemGroup Condition="$([MSBuild]::IsTargetFrameworkCompatible('$(TargetFramework)', 'net11.0'))">
                <PackageVersion Include="Some.Package" Version="11.0.5" />
              </ItemGroup>
            </Project>
            """
        );

        var task = Run([.. ThreePins, "required|Some.Package|net12.0|12.0.0", "below|Some.Package|net12.0"]);

        await Verify(Result(task));
    }

    [Test]
    public async Task PackageWithOneEntry_ThatGetsAPinPerTargetFramework_IsSplit()
    {
        Write(
            """
            <Project>
              <ItemGroup>
                <PackageVersion Include="Some.Package" Version="10.0.4" />
              </ItemGroup>
            </Project>
            """
        );

        var task = Run([.. TwoPins, "required|Some.Package|net11.0|11.0.1", "below|Some.Package|net11.0"]);

        await Verify(Result(task));
    }

    [Test]
    public async Task PinsAtTheSameVersion_ShareOneEntry()
    {
        var task = Run(
            [
                "pin|Some.Package||1.2.3",
                "pin|Some.Package|net11.0|1.2.3",
                "required|Some.Package|net10.0|1.2.3",
                "missing|Some.Package|net10.0",
                "required|Some.Package|net11.0|1.2.3",
                "missing|Some.Package|net11.0",
            ]
        );

        await Verify(Result(task));
    }

    [Test]
    public async Task EntryOfTheRepositorysOwn_IsKept_AndAPackageWithOnePinGetsAnEntryForTheProjectsTargetFrameworkAlone()
    {
        Write(
            """
            <Project>
              <ItemGroup Condition="'$(TargetFramework)' == 'net9.0'">
                <PackageVersion Include="Some.Package" Version="0.9.0" />
              </ItemGroup>
            </Project>
            """
        );

        var task = Run(["pin|Some.Package||1.2.3", "required|Some.Package|net10.0|1.2.3", "missing|Some.Package|net10.0", "required|Some.Package|net9.0|1.2.3"]);

        await Verify(Result(task));
    }

    [Test]
    public async Task PruneCandidate_ForATargetFrameworkNoProjectIsOn_IsRemoved_AndTheOthersStay()
    {
        Write(
            """
            <Project>
              <ItemGroup Condition="!$([MSBuild]::IsTargetFrameworkCompatible('$(TargetFramework)', 'net11.0'))">
                <PackageVersion Include="Some.Package" Version="10.0.1" />
              </ItemGroup>
              <ItemGroup Condition="$([MSBuild]::IsTargetFrameworkCompatible('$(TargetFramework)', 'net11.0')) and !$([MSBuild]::IsTargetFrameworkCompatible('$(TargetFramework)', 'net12.0'))">
                <PackageVersion Include="Some.Package" Version="11.0.1" />
              </ItemGroup>
              <ItemGroup Condition="$([MSBuild]::IsTargetFrameworkCompatible('$(TargetFramework)', 'net12.0'))">
                <PackageVersion Include="Some.Package" Version="12.0.0" />
              </ItemGroup>
            </Project>
            """
        );

        var task = Run(
            ["manageable|Some.Package", .. ThreePins, "required|Some.Package|net10.0|10.0.1", "keep|Some.Package|net12.0"],
            pruneCandidates: ["Some.Package|net11.0..net12.0"]
        );

        await Verify(Result(task));
    }

    [Test]
    public async Task PruneCandidate_ThatADirectoryBuildFileReferences_Stays()
    {
        Write(
            """
            <Project>
              <ItemGroup>
                <PackageVersion Include="In.Props" Version="1.0.0" />
                <PackageVersion Include="In.Targets" Version="1.0.0" />
                <PackageVersion Include="Unused" Version="1.0.0" />
              </ItemGroup>
            </Project>
            """
        );
        File.WriteAllText(Path.Combine(_directory, "Directory.Build.props"), """<Project><ItemGroup><PackageReference Include="In.Props" /></ItemGroup></Project>""");
        Directory.CreateDirectory(Path.Combine(_directory, "src"));
        File.WriteAllText(
            Path.Combine(_directory, "src", "Directory.Build.targets"),
            """<Project><ItemGroup><PackageReference Update="Other;In.Targets" PrivateAssets="all" /></ItemGroup></Project>"""
        );

        var task = Run(
            ["manageable|In.Props", "manageable|In.Targets", "manageable|Unused"],
            pruneCandidates: ["In.Props|", "In.Targets|", "Unused|"],
            scanDirectory: _directory
        );

        await Verify(Result(task));
    }

    /// <summary>
    ///     What a run left: the task's outputs and Dovetail.Packages.props as it now is.
    /// </summary>
    private object Result(UpdatePackageVersions task) =>
        new
        {
            task.Failure,
            Added = task.Added.Select(z => $"{z.ItemSpec} {z.GetMetadata("Version")} ({z.GetMetadata("Bucket")})").ToArray(),
            File = File.Exists(FilePath) ? File.ReadAllText(FilePath) : "(no file)",
        };

    // A package with a base pin and one from net11.0 on, and the same with one more from net12.0 on.
    private static readonly string[] TwoPins = ["pin|Some.Package||10.0.1", "pin|Some.Package|net11.0|11.0.1"];
    private static readonly string[] ThreePins = [.. TwoPins, "pin|Some.Package|net12.0|12.0.0"];

    private void Write(string content) => File.WriteAllText(FilePath, content);

    private UpdatePackageVersions Run(string[] lines, string[]? pruneCandidates = null, string coverageFile = "", string scanDirectory = "")
    {
        var task = new UpdatePackageVersions
        {
            BuildEngine = new TestBuildEngine(),
            File = FilePath,
            LockDirectory = Path.Combine(_directory, "state"),
            Lines = [.. lines.Select(ITaskItem (z) => new TaskItem(z))],
            PruneCandidates = [.. ( pruneCandidates ?? [] ).Select(ITaskItem (z) => new TaskItem(z))],
            CoverageFile = coverageFile,
            ScanDirectory = scanDirectory,
        };
        return !task.Execute() ? throw new InvalidOperationException("UpdatePackageVersions never fails a build.") : task;
    }
}

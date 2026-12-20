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
        var task = Run(["manageable|Some.Package", "required|Some.Package|false|net10.0|1.2.3||", "missing|Some.Package|net10.0"]);

        await task.Failure.Should().BeEmpty();
        await task.Added.Select(z => z.ItemSpec + " " + z.GetMetadata("Version")).Should().BeEquivalentTo(["Some.Package 1.2.3"]);
        await File.ReadAllText(FilePath).Should().Contain("<PackageVersion Include=\"Some.Package\" Version=\"1.2.3\" />");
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

        var task = Run(["required|Above|false|net10.0|2.0.0||", "required|Below|false|net10.0|2.0.0||", "below|Below|net10.0"]);

        await task.Failure.Should().BeEmpty();
        var text = File.ReadAllText(FilePath);
        await text.Should().Contain("<PackageVersion Include=\"Above\" Version=\"9.0.0\" />");
        await text.Should().Contain("<PackageVersion Include=\"Below\" Version=\"2.0.0\" />");
        await text.Should().Contain("<!-- kept -->");
    }

    [Test]
    public async Task PackagePerTargetFramework_GetsAnEntryUnderEachCondition()
    {
        var task = Run(
            [
                "required|Some.Package|true|net10.0|10.0.1|10.0.1|11.0.1",
                "missing|Some.Package|net10.0",
                "required|Some.Package|true|net11.0|11.0.1|10.0.1|11.0.1",
                "missing|Some.Package|net11.0",
            ]
        );

        await task.Failure.Should().BeEmpty();
        await task.Added.Select(z => z.GetMetadata("Bucket") + " " + z.GetMetadata("Version")).Should().BeEquivalentTo(["net10.0 10.0.1", "net11.0 11.0.1"]);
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

        await task.Failure.Should().BeEmpty();
        var text = File.ReadAllText(FilePath);
        await text.Should().Contain("Include=\"Kept\"");
        await text.Should().NotContain("Include=\"Unused\"");
    }

    [Test]
    public async Task PruneCandidates_StayWhenTheCoverageOfTheOtherProjectsIsIncomplete()
    {
        const string content = """
            <Project>
              <ItemGroup>
                <PackageVersion Include="Unused" Version="1.0.0" />
              </ItemGroup>
            </Project>
            """;
        Write(content);

        var task = Run(["manageable|Unused"], pruneCandidates: ["Unused|"], coverageFile: Path.Combine(_directory, "missing-coverage.txt"));

        await task.Failure.Should().BeEmpty();
        await File.ReadAllText(FilePath).Should().BeEqualTo(content);
    }

    [Test]
    public async Task NothingToDo_WritesNoFile()
    {
        var task = Run(["manageable|Some.Package", "required|Some.Package|false|net10.0|1.2.3||"]);

        await task.Failure.Should().BeEmpty();
        await File.Exists(FilePath).Should().BeFalse();
    }

    private void Write(string content) => File.WriteAllText(FilePath, content);

    private UpdatePackageVersions Run(string[] lines, string[]? pruneCandidates = null, string coverageFile = "")
    {
        var task = new UpdatePackageVersions
        {
            BuildEngine = new TestBuildEngine(),
            File = FilePath,
            LockDirectory = Path.Combine(_directory, "state"),
            Lines = [.. lines.Select(ITaskItem (z) => new TaskItem(z))],
            PruneCandidates = [.. ( pruneCandidates ?? [] ).Select(ITaskItem (z) => new TaskItem(z))],
            CoverageFile = coverageFile,
        };
        return  !task.Execute()  ? throw new InvalidOperationException("UpdatePackageVersions never fails a build.") : task;
    }
}

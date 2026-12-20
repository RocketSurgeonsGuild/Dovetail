using System.Xml.Linq;
using Microsoft.Build.Framework;
using Microsoft.Build.Utilities;

namespace Joinery.Dovetail.Build.Tasks;

/// <summary>
///     Reads the journal of one restore (the lines every project wrote, see Joinery.Dovetail.PackageVersions.Restore.targets) for its
///     leader (Joinery.Dovetail.PackageVersions.proj), and works out what a removal would take from Dovetail.Packages.props.
/// </summary>
/// <remarks>
///     It never fails the restore: when the journal or the file can't be read it returns what it has, and nothing is removed.
/// </remarks>
[PublicAPI]
public sealed class ReadPackageVersionsJournal : Microsoft.Build.Utilities.Task
{
    /// <summary>
    ///     Dovetail.Packages.props.
    /// </summary>
    [Required]
    public string File { get; set; } = "";

    /// <summary>
    ///     This user's folder for the file: the journal of each restore is a folder under its <c>sessions</c>.
    /// </summary>
    [Required]
    public string StateDirectory { get; set; } = "";

    /// <summary>
    ///     This restore (MSBuildRestoreSessionId).
    /// </summary>
    [Required]
    public string Session { get; set; } = "";

    /// <summary>
    ///     Every line of the journal.
    /// </summary>
    [Output]
    public ITaskItem[] Lines { get; set; } = [];

    /// <summary>
    ///     Whether any project is on a continuous integration build, where the file is never written.
    /// </summary>
    [Output]
    public bool ReadOnly { get; set; }

    /// <summary>
    ///     The entries a removal would take, as <c>Id|range</c>: the file's entries of the packages Dovetail manages that no project
    ///     of the restore relies on. Empty unless every project asked for removal (a restore of a solution).
    /// </summary>
    [Output]
    public ITaskItem[] PruneCandidates { get; set; } = [];

    /// <summary>
    ///     The projects under the file's folder that took no part in the restore, when there is anything to remove: what they need
    ///     has to be known first.
    /// </summary>
    [Output]
    public ITaskItem[] RepositoryProjects { get; set; } = [];

    /// <inheritdoc />
    public override bool Execute()
    {
        try
        {
            var sessions = Path.Combine(StateDirectory, "sessions");
            var session = Path.Combine(sessions, Session);
            RemoveStaleSessions(sessions, session);

            var lines = Directory.Exists(session)
                ? Directory.EnumerateFiles(session, "*.txt").SelectMany(System.IO.File.ReadAllLines).Where(z => z.Length > 0).ToList()
                : [];
            Lines = [.. lines.Select(z => new TaskItem(PackageVersionsFile.Escape(z)))];
            ReadOnly = lines.Contains("readonly|true");

            // Removal only when every project asks for it.
            if (ReadOnly || !lines.Contains("prune|true") || lines.Contains("prune|false") || !System.IO.File.Exists(File))
            {
                return true;
            }

            var manageable = new HashSet<string>(Values(lines, "manageable|"), PackageVersionsFile.Ids);
            // What each project of the restore needs: the package, and the project's target framework.
            var needs = Values(lines, "required|").Concat(Values(lines, "keep|")).Select(z => z.Split('|')).Where(z => z.Length > 1).ToList();
            var root = XDocument.Load(File).Root;
            if (root == null)
            {
                return true;
            }

            var candidates = PackageVersionsFile.ReadEntries(root)
                .Where(z => z.Bucket != null && manageable.Contains(z.Id))
                .Where(z => !needs.Any(need => PackageVersionsFile.Ids.Equals(need[0], z.Id) && PackageVersionsFile.InRange(need[1], z.Bucket!)))
                .Select(z => z.Id + "|" + z.Bucket)
                .Distinct(PackageVersionsFile.Ids)
                .ToList();
            if (candidates.Count == 0)
            {
                return true;
            }

            var participants = new HashSet<string>(Values(lines, "project|").Select(Path.GetFullPath), PackageVersionsFile.Ids);
            var directory = Path.GetDirectoryName(Path.GetFullPath(File))!;
            RepositoryProjects =
            [
                .. PackageVersionsFile.WalkDirectories(directory)
                    .SelectMany(Directory.EnumerateFiles)
                    .Where(z => Path.GetExtension(z) is ".csproj" or ".fsproj" or ".vbproj")
                    .Select(Path.GetFullPath)
                    .Where(z => !participants.Contains(z))
                    .Select(z => new TaskItem(PackageVersionsFile.Escape(z))),
            ];
            PruneCandidates = [.. candidates.Select(z => new TaskItem(z))];
        }
        catch (Exception exception)
        {
            PruneCandidates = [];
            RepositoryProjects = [];
            Log.LogMessage(MessageImportance.Normal, "Dovetail: not removing entries from Dovetail.Packages.props: could not read the restore's journal or {0} ({1}).", File, exception.Message);
        }

        return true;
    }

    private static IEnumerable<string> Values(IEnumerable<string> lines, string prefix) =>
        lines.Where(z => z.StartsWith(prefix, StringComparison.Ordinal)).Select(z => z.Substring(prefix.Length));

    // The journals of restores more than an hour old (this one's stays: another leader, of another SDK version, may still read it).
    private static void RemoveStaleSessions(string sessions, string session)
    {
        if (!Directory.Exists(sessions))
        {
            return;
        }

        var cutoff = DateTime.UtcNow.AddHours(-1);
        foreach (var directory in Directory.EnumerateDirectories(sessions))
        {
            try
            {
                if (!PackageVersionsFile.Ids.Equals(Path.GetFullPath(directory), Path.GetFullPath(session)) && Directory.GetLastWriteTimeUtc(directory) < cutoff)
                {
                    Directory.Delete(directory, recursive: true);
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // Another restore is cleaning up too, or still holds a file: the next one tries again.
            }
        }
    }
}

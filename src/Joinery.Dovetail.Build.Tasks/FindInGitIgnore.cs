using Microsoft.Build.Framework;

namespace Joinery.Dovetail.Build.Tasks;

/// <summary>
///     Whether a <c>.gitignore</c> at or above <see cref="Directory" /> mentions any of <see cref="Patterns" />
///     (Joinery.Dovetail.Configuration.targets warns when none ignores the developer-only configuration files).
/// </summary>
/// <remarks>
///     Git applies every <c>.gitignore</c> between a file and the repository root, so one in a parent folder counts too. A pattern
///     counts when a <c>.gitignore</c> contains its text: a substring check, not git's matching. A file that can't be read is skipped.
/// </remarks>
[PublicAPI]
public sealed class FindInGitIgnore : Microsoft.Build.Utilities.Task
{
    /// <summary>
    ///     The folder to start from, usually the project's.
    /// </summary>
    [Required]
    public string Directory { get; set; } = "";

    /// <summary>
    ///     The texts to look for; any one of them is enough.
    /// </summary>
    [Required]
    public ITaskItem[] Patterns { get; set; } = [];

    /// <summary>
    ///     Whether a <c>.gitignore</c> has one of the patterns.
    /// </summary>
    [Output]
    public bool Found { get; set; }

    /// <inheritdoc />
    public override bool Execute()
    {
        Found = false;
        var patterns = Patterns.Select(z => z.ItemSpec).Where(z => z.Length > 0).ToList();
        for (var directory = new DirectoryInfo(Directory); directory != null && !Found; directory = directory.Parent)
        {
            var file = Path.Combine(directory.FullName, ".gitignore");
            try
            {
                if (File.Exists(file))
                {
                    var text = File.ReadAllText(file);
                    Found = patterns.Any(z => text.Contains(z));
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                Log.LogMessage(MessageImportance.Low, "Dovetail: could not read {0} ({1}).", file, exception.Message);
            }
        }

        return true;
    }
}

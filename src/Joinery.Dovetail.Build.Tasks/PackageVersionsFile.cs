using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Joinery.Dovetail.Build.Tasks;

/// <summary>
///     What <see cref="UpdatePackageVersions" /> and <see cref="ReadPackageVersionsJournal" /> share about Dovetail.Packages.props: the
///     two conditions Dovetail writes, the entries of a file with the target framework each applies to, and how versions compare.
/// </summary>
internal static class PackageVersionsFile
{
    /// <summary>
    ///     The condition of the entries for net11.0 and later.
    /// </summary>
    public const string Net11Condition = "$([MSBuild]::IsTargetFrameworkCompatible('$(TargetFramework)', 'net11.0'))";

    /// <summary>
    ///     The condition of the entries for target frameworks before net11.0.
    /// </summary>
    public const string Net10Condition = "!" + Net11Condition;

    /// <summary>
    ///     The buckets an entry Dovetail writes can be in, in the order their groups are written: no condition, net10.0, net11.0.
    /// </summary>
    public static readonly string[] Buckets = ["", "net10.0", "net11.0"];

    /// <summary>
    ///     Package ids, journal keys and paths compare ignoring case, as MSBuild items do.
    /// </summary>
    public static readonly StringComparer Ids = StringComparer.OrdinalIgnoreCase;

    private static readonly Regex Whitespace = new(@"\s+", RegexOptions.CultureInvariant);
    private static readonly Regex PlainVersion = new(@"^\d+(\.\d+){1,3}(-[0-9A-Za-z][0-9A-Za-z.-]*)?$", RegexOptions.CultureInvariant);
    private static readonly string SqueezedNet10Condition = Whitespace.Replace(Net10Condition, "");
    private static readonly string SqueezedNet11Condition = Whitespace.Replace(Net11Condition, "");

    /// <summary>
    ///     The bucket a condition stands for: <c>""</c> for none, <c>net10.0</c> or <c>net11.0</c> for the two Dovetail writes (white
    ///     space aside), <see langword="null" /> for any other, which makes the entry the repository's own.
    /// </summary>
    public static string? CanonicalBucket(string? condition)
    {
        if (string.IsNullOrWhiteSpace(condition))
        {
            return "";
        }

        var squeezed = Whitespace.Replace(condition, "");
        return squeezed == SqueezedNet10Condition ? "net10.0"
            : squeezed == SqueezedNet11Condition ? "net11.0"
            : null;
    }

    /// <summary>
    ///     Whether <paramref name="element" /> is an <c>ItemGroup</c>.
    /// </summary>
    public static bool IsItemGroup(XElement element) => element.Name.LocalName == "ItemGroup";

    /// <summary>
    ///     Whether <paramref name="element" /> is a <c>PackageVersion</c> with an <c>Include</c>.
    /// </summary>
    public static bool IsEntry(XElement element) => element.Name.LocalName == "PackageVersion" && (string?)element.Attribute("Include") != null;

    /// <summary>
    ///     Every entry of the file with its bucket, from the condition of its group and its own.
    /// </summary>
    public static List<PackageVersionEntry> ReadEntries(XElement root)
    {
        var entries = new List<PackageVersionEntry>();
        foreach (var group in root.Elements().Where(IsItemGroup))
        {
            var groupBucket = CanonicalBucket((string?)group.Attribute("Condition"));
            foreach (var element in group.Elements().Where(IsEntry))
            {
                var elementBucket = CanonicalBucket((string?)element.Attribute("Condition"));
                var bucket = groupBucket == null || elementBucket == null ? null
                    : elementBucket == "" ? groupBucket
                    : groupBucket == "" || groupBucket == elementBucket ? elementBucket
                    : null;
                entries.Add(new(element, (string)element.Attribute("Include")!, bucket));
            }
        }

        return entries;
    }

    /// <summary>
    ///     Whether <paramref name="version" /> is a single version (not a range, not floating), which is all Dovetail ever raises.
    /// </summary>
    public static bool IsPlainVersion(string version) => PlainVersion.IsMatch(version);

    /// <summary>
    ///     The major version of a plain version.
    /// </summary>
    public static string Major(string version) => version.Split('.', '-')[0];

    /// <summary>
    ///     The higher of two plain versions; an empty one loses.
    /// </summary>
    public static string Max(string left, string right) =>
        string.IsNullOrEmpty(left) ? right
        : string.IsNullOrEmpty(right) ? left
        : CompareVersions(left, right) >= 0 ? left
        : right;

    /// <summary>
    ///     Compares two plain versions the way NuGet does: up to four numbers, then a release above its prereleases, then the
    ///     prerelease labels one by one (numbers below text).
    /// </summary>
    public static int CompareVersions(string left, string right)
    {
        var leftParts = left.Split(['-'], 2);
        var rightParts = right.Split(['-'], 2);
        var leftNumbers = leftParts[0].Split('.');
        var rightNumbers = rightParts[0].Split('.');
        for (var i = 0; i < 4; i++)
        {
            var x = i < leftNumbers.Length ? long.Parse(leftNumbers[i]) : 0;
            var y = i < rightNumbers.Length ? long.Parse(rightNumbers[i]) : 0;
            if (x != y)
            {
                return x < y ? -1 : 1;
            }
        }

        if (leftParts.Length == 1 || rightParts.Length == 1)
        {
            return leftParts.Length == rightParts.Length ? 0 : leftParts.Length == 1 ? 1 : -1;
        }

        var leftLabels = leftParts[1].Split('.');
        var rightLabels = rightParts[1].Split('.');
        for (var i = 0; i < Math.Min(leftLabels.Length, rightLabels.Length); i++)
        {
            var leftIsNumber = long.TryParse(leftLabels[i], out var leftNumber);
            var rightIsNumber = long.TryParse(rightLabels[i], out var rightNumber);
            var compared = leftIsNumber && rightIsNumber ? leftNumber.CompareTo(rightNumber)
                : leftIsNumber ? -1
                : rightIsNumber ? 1
                : string.Compare(leftLabels[i], rightLabels[i], StringComparison.OrdinalIgnoreCase);
            if (compared != 0)
            {
                return compared;
            }
        }

        return leftLabels.Length.CompareTo(rightLabels.Length);
    }

    /// <summary>
    ///     <paramref name="value" /> as the item spec of a task item, which MSBuild unescapes.
    /// </summary>
    public static string Escape(string value)
    {
        var escaped = new System.Text.StringBuilder(value.Length);
        foreach (var character in value)
        {
            if (character is '%' or '*' or '?' or '@' or '$' or '(' or ')' or ';' or '\'')
            {
                escaped.Append('%').Append(( (int)character ).ToString("X2"));
            }
            else
            {
                escaped.Append(character);
            }
        }

        return escaped.ToString();
    }

    /// <summary>
    ///     The folders under <paramref name="root" /> worth looking in, <paramref name="root" /> first: not hidden ones, build output
    ///     or node_modules, and not links (a symbolic link or a junction leads elsewhere, or back up the tree).
    /// </summary>
    public static IEnumerable<string> WalkDirectories(string root)
    {
        var pending = new Stack<string>();
        pending.Push(root);
        while (pending.Count > 0)
        {
            var directory = pending.Pop();
            yield return directory;
            foreach (var child in Directory.EnumerateDirectories(directory))
            {
                var name = Path.GetFileName(child);
                if (name.StartsWith(".", StringComparison.Ordinal) || name is "bin" or "obj" or "node_modules")
                {
                    continue;
                }

                if (( File.GetAttributes(child) & FileAttributes.ReparsePoint ) != 0)
                {
                    continue;
                }

                pending.Push(child);
            }
        }
    }
}

/// <summary>
///     One <c>PackageVersion</c> of Dovetail.Packages.props.
/// </summary>
internal sealed class PackageVersionEntry(XElement element, string id, string? bucket)
{
    /// <summary>
    ///     The element in the file.
    /// </summary>
    public XElement Element { get; } = element;

    /// <summary>
    ///     The package id.
    /// </summary>
    public string Id { get; } = id;

    /// <summary>
    ///     <c>""</c> without a condition, <c>net10.0</c> or <c>net11.0</c>, <see langword="null" /> for an entry under any other
    ///     condition (the repository's own).
    /// </summary>
    public string? Bucket { get; } = bucket;
}

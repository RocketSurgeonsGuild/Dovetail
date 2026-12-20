using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Joinery.Dovetail.Build.Tasks;

/// <summary>
///     What <see cref="UpdatePackageVersions" /> and <see cref="ReadPackageVersionsJournal" /> share about Dovetail.Packages.props: the
///     conditions Dovetail writes, the entries of a file with the target frameworks each applies to, and how versions compare.
/// </summary>
/// <remarks>
///     <para>
///         A package has one pin, or a pin per target framework: a base version, and one from each target framework that needs another
///         (<c>net11.0</c>, <c>net12.0</c>, ...). Those target frameworks cut the entries of the package into ranges, each with a
///         condition of its own: below the first, from one up to the next, from the last on.
///     </para>
///     <para>
///         A range is written <c>lower..upper</c> (<c>..net11.0</c>, <c>net11.0..net12.0</c>, <c>net12.0..</c>), and <c>""</c> is the
///         entry without a condition. Nothing here knows a target framework by name.
///     </para>
/// </remarks>
internal static class PackageVersionsFile
{
    /// <summary>
    ///     The range of an entry without a condition, and of a package with one pin.
    /// </summary>
    public const string Unconditional = "";

    /// <summary>
    ///     A target framework that every range takes in: one nobody could name (a file-based app that sets none).
    /// </summary>
    public const string AnyTargetFramework = "any";

    /// <summary>
    ///     Package ids, journal keys and paths compare ignoring case, as MSBuild items do.
    /// </summary>
    public static readonly StringComparer Ids = StringComparer.OrdinalIgnoreCase;

    private const string Compatible = @"\$\(\[MSBuild\]::IsTargetFrameworkCompatible\('\$\(TargetFramework\)','(?<{0}>[^']+)'\)\)";

    private static readonly Regex Whitespace = new(@"\s+", RegexOptions.CultureInvariant);
    private static readonly Regex PlainVersion = new(@"^\d+(\.\d+){1,3}(-[0-9A-Za-z][0-9A-Za-z.-]*)?$", RegexOptions.CultureInvariant);
    private static readonly Regex NetTargetFramework = new(@"^net(\d+)\.(\d+)", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    // The conditions Dovetail writes, without white space: from lower on, below upper, or both.
    private static readonly Regex RangeCondition = new(
        "^(?:" + string.Format(Compatible, "lower") + "(?:and!" + string.Format(Compatible, "upper") + ")?|!" + string.Format(Compatible, "onlyUpper") + ")$",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase
    );

    /// <summary>
    ///     The range from <paramref name="lower" /> (or every target framework below <paramref name="upper" />) up to
    ///     <paramref name="upper" /> (or every one from <paramref name="lower" /> on).
    /// </summary>
    public static string Range(string lower, string upper) => lower.Length == 0 && upper.Length == 0 ? Unconditional : lower + ".." + upper;

    /// <summary>
    ///     The target framework a range starts at, or <c>""</c>.
    /// </summary>
    public static string Lower(string range) => range.Length == 0 ? "" : range.Substring(0, range.IndexOf("..", StringComparison.Ordinal));

    /// <summary>
    ///     The target framework a range stops before, or <c>""</c>.
    /// </summary>
    public static string Upper(string range) => range.Length == 0 ? "" : range.Substring(range.IndexOf("..", StringComparison.Ordinal) + 2);

    /// <summary>
    ///     The condition of the entries of a range, or <see langword="null" /> for the range without one.
    /// </summary>
    public static string? Condition(string range)
    {
        static string Call(string targetFramework) => "$([MSBuild]::IsTargetFrameworkCompatible('$(TargetFramework)', '" + targetFramework + "'))";
        var lower = Lower(range);
        var upper = Upper(range);
        return lower.Length == 0 && upper.Length == 0 ? null
            : upper.Length == 0 ? Call(lower)
            : lower.Length == 0 ? "!" + Call(upper)
            : Call(lower) + " and !" + Call(upper);
    }

    /// <summary>
    ///     A range as a message names it: nothing for the one without a condition.
    /// </summary>
    public static string Describe(string? range)
    {
        if (string.IsNullOrEmpty(range))
        {
            return "";
        }

        var lower = Lower(range!);
        var upper = Upper(range!);
        return upper.Length == 0 ? lower + " and later"
            : lower.Length == 0 ? "before " + upper
            : lower + " to " + upper;
    }

    /// <summary>
    ///     The range a condition stands for: <c>""</c> for none, the range of one Dovetail writes (white space aside),
    ///     <see langword="null" /> for any other, which makes the entry the repository's own.
    /// </summary>
    public static string? CanonicalBucket(string? condition)
    {
        if (string.IsNullOrWhiteSpace(condition))
        {
            return Unconditional;
        }

        var match = RangeCondition.Match(Whitespace.Replace(condition, ""));
        return !match.Success ? null
            : match.Groups["onlyUpper"].Success ? Range("", match.Groups["onlyUpper"].Value)
            : Range(match.Groups["lower"].Value, match.Groups["upper"].Value);
    }

    /// <summary>
    ///     Orders two target frameworks: <c>netN.M</c> by number, anything else by name. <c>""</c> comes first.
    /// </summary>
    public static int CompareTargetFrameworks(string left, string right)
    {
        var x = NetTargetFramework.Match(left);
        var y = NetTargetFramework.Match(right);
        if (x.Success && y.Success)
        {
            var major = int.Parse(x.Groups[1].Value).CompareTo(int.Parse(y.Groups[1].Value));
            return major != 0 ? major : int.Parse(x.Groups[2].Value).CompareTo(int.Parse(y.Groups[2].Value));
        }

        return string.Compare(left, right, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    ///     Whether a project on <paramref name="targetFramework" /> is compatible with <paramref name="minimum" />, for the target
    ///     frameworks a pin can name: a <c>netN.M</c> one (with or without a platform) is compatible with every <c>netN.M</c> up to
    ///     its own, and anything else (<c>netstandard2.0</c>, <c>net48</c>) only with itself.
    /// </summary>
    public static bool IsCompatible(string targetFramework, string minimum)
    {
        if (targetFramework == AnyTargetFramework)
        {
            return true;
        }

        var x = NetTargetFramework.Match(targetFramework);
        var y = NetTargetFramework.Match(minimum);
        // net5.0 and later; "net48" and "net472" have no dot, and netcoreapp, netstandard and the rest don't match at all.
        return x.Success && y.Success && int.Parse(x.Groups[1].Value) >= 5 && int.Parse(y.Groups[1].Value) >= 5
            ? CompareTargetFrameworks(targetFramework, minimum) >= 0
            : string.Equals(targetFramework, minimum, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    ///     Whether an entry in <paramref name="range" /> applies to a project on <paramref name="targetFramework" />.
    /// </summary>
    public static bool InRange(string targetFramework, string range)
    {
        if (range.Length == 0 || targetFramework == AnyTargetFramework)
        {
            return true;
        }

        var lower = Lower(range);
        var upper = Upper(range);
        return ( lower.Length == 0 || IsCompatible(targetFramework, lower) ) && ( upper.Length == 0 || !IsCompatible(targetFramework, upper) );
    }

    /// <summary>
    ///     Whether two ranges share a target framework.
    /// </summary>
    public static bool Overlap(string left, string right)
    {
        static bool Before(string lower, string upper) => lower.Length == 0 || upper.Length == 0 || CompareTargetFrameworks(lower, upper) < 0;
        return Before(Lower(left), Upper(right)) && Before(Lower(right), Upper(left));
    }

    /// <summary>
    ///     Orders two ranges as their groups are written: the one without a condition, then from the lowest target framework up.
    /// </summary>
    public static int CompareRanges(string left, string right)
    {
        if (left.Length == 0 || right.Length == 0)
        {
            return left.Length > 0 ? 1 : right.Length > 0 ? -1 : 0;
        }

        var lower = CompareTargetFrameworks(Lower(left), Lower(right));
        if (lower != 0)
        {
            return lower;
        }

        var x = Upper(left);
        var y = Upper(right);
        return x.Length == 0 || y.Length == 0 ? y.Length.CompareTo(x.Length) : CompareTargetFrameworks(x, y);
    }

    /// <summary>
    ///     The ranges of a package, lowest first, each with its pin, from its <paramref name="pins" /> (the target framework a pin
    ///     starts at, <c>""</c> for the base one, and its version). A pin at the same version as the one below it starts no range.
    /// </summary>
    public static List<KeyValuePair<string, string>> Ranges(IEnumerable<KeyValuePair<string, string>> pins)
    {
        var all = pins.ToList();
        var version = all.Where(z => z.Key.Length == 0).Select(z => z.Value).Aggregate("", Max);
        var starts = new List<KeyValuePair<string, string>> { new("", version) };
        foreach (var start in all.Where(z => z.Key.Length > 0).GroupBy(z => z.Key, Ids).OrderBy(z => z.Key, Comparer<string>.Create(CompareTargetFrameworks)))
        {
            var pin = start.Select(z => z.Value).Aggregate("", Max);
            if (pin != version)
            {
                starts.Add(new(start.Key, pin));
                version = pin;
            }
        }

        return [.. starts.Select((z, i) => new KeyValuePair<string, string>(Range(z.Key, i + 1 < starts.Count ? starts[i + 1].Key : ""), z.Value))];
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
    ///     The range of target frameworks the entry applies to (<see cref="PackageVersionsFile.Range" />): <c>""</c> without a
    ///     condition, <see langword="null" /> for an entry under a condition Dovetail does not write (the repository's own).
    /// </summary>
    public string? Bucket { get; } = bucket;
}

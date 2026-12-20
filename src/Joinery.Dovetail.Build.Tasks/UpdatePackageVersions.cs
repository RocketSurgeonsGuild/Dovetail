using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using Microsoft.Build.Framework;
using Microsoft.Build.Utilities;

namespace Joinery.Dovetail.Build.Tasks;

/// <summary>
///     The one task that writes Dovetail.Packages.props (DovetailEnableCentralPackageVersions), for the restore's leader
///     (Joinery.Dovetail.PackageVersions.proj) and the build's check (Joinery.Dovetail.PackageVersions.Items.targets).
/// </summary>
/// <remarks>
///     <para>
///         <see cref="Lines" /> are journal lines (see Joinery.Dovetail.PackageVersions.Items.targets):
///     </para>
///     <list type="bullet">
///         <item><c>manageable|Id</c>: a package the file can hold.</item>
///         <item><c>required|Id|PerTargetFramework|Bucket|SdkVersion|Net10|Net11</c>: a project needs the package (on target framework Bucket).</item>
///         <item><c>keep|Id|Bucket</c>: a project relies on the entry, but would not have it added.</item>
///         <item><c>missing|Id|Bucket</c>: the project found no version of the package at all.</item>
///         <item><c>below|Id|Bucket</c>: the project found a version below the pin.</item>
///     </list>
///     <para>
///         Under a lock (a file in <see cref="LockDirectory" />, held while the file is read and written), it adds an entry for each
///         required package the file lacks, at the pin; raises a plain version below the pin (never lowers one, never touches a range or
///         a floating version); and removes the <see cref="PruneCandidates" /> that no project, nor any file-based app under
///         <see cref="ScanDirectory" />, needs. An entry whose condition is not one of the two Dovetail writes is the repository's: it
///         is kept as it is, and on a target framework where its condition doesn't hold (a project's <c>missing|</c> line says so) the
///         package gets Dovetail's entry as well. The file is edited in place (comments and anything else in it stay), and only written
///         when its text changes, through a temporary file that replaces it.
///     </para>
///     <para>
///         It never fails the build: what went wrong is returned in <see cref="Failure" />.
///     </para>
/// </remarks>
[PublicAPI]
public sealed class UpdatePackageVersions : Microsoft.Build.Utilities.Task
{
    private static readonly Regex Directive = new(@"^#:(\w+)\s+([^\s@=]+)(?:[\s@=]+(\S+))?", RegexOptions.CultureInvariant);
    private static readonly Regex TargetFrameworkMajor = new(@"^net(\d+)\.", RegexOptions.CultureInvariant);

    // The SDKs whose file-based apps never reach the generic host (Joinery.Dovetail.HostDetection.targets), so never get
    // Microsoft.Extensions.Hosting or OpenTelemetry.Extensions.Hosting.
    private static readonly string[] OtherHosts = [".Web", ".Razor", ".WebAssembly"];

    /// <summary>
    ///     Dovetail.Packages.props.
    /// </summary>
    [Required]
    public string File { get; set; } = "";

    /// <summary>
    ///     The folder of the lock file.
    /// </summary>
    [Required]
    public string LockDirectory { get; set; } = "";

    /// <summary>
    ///     The journal lines of the projects being restored or built.
    /// </summary>
    public ITaskItem[] Lines { get; set; } = [];

    /// <summary>
    ///     The entries a removal would take, as <c>Id|bucket</c> (<see cref="ReadPackageVersionsJournal.PruneCandidates" />). Nothing is
    ///     removed without any.
    /// </summary>
    public ITaskItem[] PruneCandidates { get; set; } = [];

    /// <summary>
    ///     The journal lines of the projects the restore left out, one a line, ending in <c>complete|true</c>: they only keep entries.
    ///     When set, nothing is removed unless the file is there and complete.
    /// </summary>
    public string CoverageFile { get; set; } = "";

    /// <summary>
    ///     The folder searched for file-based apps on a Dovetail SDK, whose entries are kept.
    /// </summary>
    public string ScanDirectory { get; set; } = "";

    /// <summary>
    ///     The entries added: the package id, with <c>Version</c> and <c>Bucket</c>.
    /// </summary>
    [Output]
    public ITaskItem[] Added { get; set; } = [];

    /// <summary>
    ///     Why the file could not be updated, or empty.
    /// </summary>
    [Output]
    public string Failure { get; set; } = "";

    /// <inheritdoc />
    public override bool Execute()
    {
        Failure = "";
        Added = [];
        var ids = PackageVersionsFile.Ids;

        // The journal.
        var manageable = new HashSet<string>(ids);
        var required = new List<Requirement>();
        var kept = new List<(string Id, string Bucket)>(); // Bucket "any": every bucket
        var missing = new HashSet<string>(ids); // Id|Bucket: an evaluation on that bucket's target framework found no version at all
        var work = false;
        foreach (var parts in Lines.Select(z => z.ItemSpec.Split('|')))
        {
            switch (parts[0])
            {
                case "manageable" when parts.Length > 1:
                    manageable.Add(parts[1]);
                    break;
                case "required" when parts.Length > 6:
                    required.Add(new(parts[1], parts[2] == "true", parts[3], parts[4], parts[5], parts[6]));
                    break;
                case "keep" when parts.Length > 2:
                    kept.Add((parts[1], parts[2]));
                    break;
                case "missing" when parts.Length > 2:
                    missing.Add(parts[1] + "|" + parts[2]);
                    work = true;
                    break;
                case "below":
                    work = true;
                    break;
                default:
                    break;
            }
        }

        var prune = ReadCoverage(kept, out var candidates) && ScanFileBasedApps(kept);
        if (!work && !prune)
        {
            return true;
        }

        FileStream? lockStream = null;
        string? temporary = null;
        try
        {
            Directory.CreateDirectory(LockDirectory);
            var lockPath = Path.Combine(LockDirectory, "Dovetail.Packages.props.lock");
            var deadline = DateTime.UtcNow.AddSeconds(60);
            while (lockStream == null)
            {
                try
                {
                    lockStream = new(lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
                }
                catch (IOException)
                {
                    if (DateTime.UtcNow > deadline)
                    {
                        Failure = "another build held " + lockPath + " for a minute";
                        return true;
                    }

                    Thread.Sleep(100);
                }
            }

            // The file as it is, edited in place: whatever else it holds (comments, other groups and elements, attributes) stays as it is.
            var existing = System.IO.File.Exists(File) ? System.IO.File.ReadAllText(File) : null;
            var document = existing != null ? XDocument.Parse(existing) : null;
            var declaration = existing != null && existing.TrimStart().StartsWith("<?xml", StringComparison.Ordinal);
            var newLine = existing != null && existing.Contains("\r\n") ? "\r\n" : "\n";
            if (document?.Root == null)
            {
                string[] header =
                [
                    "Written by Joinery.Dovetail.Sdk (DovetailEnableCentralPackageVersions): the versions of the packages the Dovetail SDKs",
                    "add to the projects of this repository. Commit this file. Restore adds the packages a project needs, raises a version",
                    "below the one the SDK pins and, on a restore of a solution, removes the packages no project needs any more.",
                    "Change a version here (or let Renovate do it); pin a package in Directory.Packages.props to take it over.",
                ];
                document = new(new XElement("Project", new XComment(newLine + string.Concat(header.Select(z => "    " + z + newLine)) + "  ")));
            }

            var root = document.Root!;
            var ns = root.Name.Namespace;
            var entries = PackageVersionsFile.ReadEntries(root);
            var log = new List<string>();
            var added = new List<ITaskItem>();

            foreach (var package in required.GroupBy(z => z.Id, ids))
            {
                var id = package.Key;
                // An entry of the repository's own (any other condition) is its to shape, and stays as it is. Evaluation knows whether its
                // condition holds: on a target framework where it doesn't, the project found no version (a missing| line), and that bucket
                // gets Dovetail's entry. One per bucket even for a package with one version (the bucket is the narrower condition).
                var foreign = entries.Any(z => ids.Equals(z.Id, id) && z.Bucket == null);
                var needs = foreign ? package.Where(z => missing.Contains(z.Id + "|" + z.Bucket)).ToList() : [.. package];
                if (needs.Count == 0)
                {
                    continue;
                }

                var perTargetFramework = package.Any(z => z.PerTargetFramework);
                var net10Pin = package.Select(z => z.Net10Version).Aggregate("", PackageVersionsFile.Max);
                var net11Pin = package.Select(z => z.Net11Version).Aggregate("", PackageVersionsFile.Max);

                // A package that now has a version per target framework replaces its single entry with one for each.
                var unconditioned = entries.FirstOrDefault(z => ids.Equals(z.Id, id) && z.Bucket == "");
                if (!foreign && perTargetFramework && unconditioned != null && net10Pin != "" && net11Pin != "")
                {
                    var old = VersionOf(unconditioned.Element, ns);
                    RemoveEntry(root, entries, unconditioned);
                    foreach (var (bucket, pin) in new[] { ("net10.0", net10Pin), ("net11.0", net11Pin) })
                    {
                        var version = !PackageVersionsFile.IsPlainVersion(old)
                         || ( PackageVersionsFile.Major(old) == PackageVersionsFile.Major(pin) && PackageVersionsFile.CompareVersions(old, pin) >= 0 )
                                ? old
                                : pin;
                        if (!entries.Any(z => ids.Equals(z.Id, id) && z.Bucket == bucket))
                        {
                            NewEntry(root, entries, id, version, bucket);
                        }
                    }

                    log.Add("split " + id + " " + old + " into one entry per target framework");
                }

                var bucketed = perTargetFramework || entries.Any(z => ids.Equals(z.Id, id) && z.Bucket != "");
                foreach (var need in needs.GroupBy(z => bucketed ? z.Bucket : ""))
                {
                    var pin = need.Select(z => z.SdkVersion).Aggregate("", PackageVersionsFile.Max);
                    var entry = entries.FirstOrDefault(z => ids.Equals(z.Id, id) && z.Bucket == need.Key)
                     ?? ( need.Key != "" ? entries.FirstOrDefault(z => ids.Equals(z.Id, id) && z.Bucket == "") : null );
                    if (entry == null)
                    {
                        NewEntry(root, entries, id, pin, need.Key);
                        var item = new TaskItem(id);
                        item.SetMetadata("Version", pin);
                        item.SetMetadata("Bucket", need.Key);
                        added.Add(item);
                        log.Add("added " + id + " " + pin + Suffix(need.Key));
                        continue;
                    }

                    var current = VersionOf(entry.Element, ns);
                    if (pin != "" && PackageVersionsFile.IsPlainVersion(current) && PackageVersionsFile.CompareVersions(current, pin) < 0)
                    {
                        SetVersion(entry.Element, ns, pin);
                        log.Add("raised " + id + " " + current + " to " + pin + Suffix(entry.Bucket));
                    }
                }
            }

            if (prune)
            {
                foreach (var entry in entries.Where(z => z.Bucket != null && manageable.Contains(z.Id) && candidates.Contains(z.Id + "|" + z.Bucket)).ToList())
                {
                    var needed = required.Any(z => ids.Equals(z.Id, entry.Id) && Covers(entry.Bucket!, z.Bucket))
                     || kept.Any(z => ids.Equals(z.Id, entry.Id) && Covers(entry.Bucket!, z.Bucket));
                    if (needed)
                    {
                        continue;
                    }

                    RemoveEntry(root, entries, entry);
                    log.Add("removed " + entry.Id + " " + VersionOf(entry.Element, ns) + Suffix(entry.Bucket));
                }
            }

            if (log.Count == 0)
            {
                return true;
            }

            var settings = new XmlWriterSettings
            {
                Indent = true,
                IndentChars = "  ",
                NewLineChars = newLine,
                NewLineHandling = NewLineHandling.Replace,
                OmitXmlDeclaration = !declaration,
                Encoding = new UTF8Encoding(false),
            };
            var buffer = new StringBuilder();
            using (var writer = XmlWriter.Create(buffer, settings))
            {
                document.Save(writer);
            }

            var text = buffer.ToString();
            if (!declaration && text.StartsWith("<?xml", StringComparison.Ordinal))
            {
                text = text.Substring(text.IndexOf("?>", StringComparison.Ordinal) + 2).TrimStart();
            }

            if (declaration)
            {
                text = Regex.Replace(text, "^<\\?xml[^>]*\\?>", "<?xml version=\"1.0\" encoding=\"utf-8\"?>");
            }

            text += newLine;
            if (text == existing)
            {
                return true;
            }

            // Written beside the file (File.Replace needs the same volume) and deleted below if it never replaces it.
            temporary = File + "." + Guid.NewGuid().ToString("N") + ".tmp";
            System.IO.File.WriteAllText(temporary, text, new UTF8Encoding(false));
            for (var attempt = 0; ; attempt++)
            {
                try
                {
                    if (System.IO.File.Exists(File))
                    {
                        System.IO.File.Replace(temporary, File, null);
                    }
                    else
                    {
                        System.IO.File.Move(temporary, File);
                    }

                    break;
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException && attempt < 10)
                {
                    Thread.Sleep(100);
                }
            }

            Added = [.. added];
            Log.LogMessage(MessageImportance.High, "Dovetail: {0}: {1}.", File, string.Join("; ", log));
        }
        catch (Exception exception)
        {
            Failure = exception.Message;
        }
        finally
        {
            if (temporary != null)
            {
                try
                {
                    if (System.IO.File.Exists(temporary))
                    {
                        System.IO.File.Delete(temporary);
                    }
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    // Left behind: nothing reads it.
                }
            }

            lockStream?.Dispose();
        }

        return true;
    }

    private static string Suffix(string? bucket) => string.IsNullOrEmpty(bucket) ? "" : " (" + bucket + ")";

    private static bool Covers(string entryBucket, string bucket) => entryBucket == "" || bucket == "any" || entryBucket == bucket;

    private static string VersionOf(XElement element, XNamespace ns) => (string?)element.Attribute("Version") ?? element.Element(ns + "Version")?.Value ?? "";

    private static void SetVersion(XElement element, XNamespace ns, string version)
    {
        if (element.Attribute("Version") == null && element.Element(ns + "Version") is { } child)
        {
            child.Value = version;
        }
        else
        {
            element.SetAttributeValue("Version", version);
        }
    }

    // A new entry goes into the first group of its bucket, in order of Include; a bucket without a group gets one, after the groups of
    // the buckets before it (or else before every other group).
    private static void NewEntry(XElement root, List<PackageVersionEntry> entries, string id, string version, string bucket)
    {
        var ns = root.Name.Namespace;
        var order = Array.IndexOf(PackageVersionsFile.Buckets, bucket);
        static string? BucketOf(XElement group) => PackageVersionsFile.CanonicalBucket((string?)group.Attribute("Condition"));
        var group = root.Elements().Where(PackageVersionsFile.IsItemGroup).FirstOrDefault(z => BucketOf(z) == bucket);
        if (group == null)
        {
            group = new(ns + "ItemGroup");
            if (bucket == "net10.0")
            {
                group.SetAttributeValue("Condition", PackageVersionsFile.Net10Condition);
            }

            if (bucket == "net11.0")
            {
                group.SetAttributeValue("Condition", PackageVersionsFile.Net11Condition);
            }

            var after = root.Elements()
                .Where(PackageVersionsFile.IsItemGroup)
                .LastOrDefault(z => BucketOf(z) is { } other && Array.IndexOf(PackageVersionsFile.Buckets, other) < order);
            var first = root.Elements().FirstOrDefault(PackageVersionsFile.IsItemGroup);
            if (after != null)
            {
                after.AddAfterSelf(group);
            }
            else if (first != null)
            {
                first.AddBeforeSelf(group);
            }
            else
            {
                root.Add(group);
            }
        }

        var element = new XElement(ns + "PackageVersion", new XAttribute("Include", id), new XAttribute("Version", version));
        var siblings = group.Elements().Where(PackageVersionsFile.IsEntry).ToList();
        var next = siblings.FirstOrDefault(z => PackageVersionsFile.Ids.Compare((string)z.Attribute("Include")!, id) > 0);
        if (next != null)
        {
            next.AddBeforeSelf(element);
        }
        else if (siblings.Count > 0)
        {
            siblings[siblings.Count - 1].AddAfterSelf(element);
        }
        else
        {
            group.Add(element);
        }

        entries.Add(new(element, id, bucket));
    }

    // An entry leaves the file; a group it leaves without elements goes too.
    private static void RemoveEntry(XElement root, List<PackageVersionEntry> entries, PackageVersionEntry entry)
    {
        var parent = entry.Element.Parent;
        entry.Element.Remove();
        entries.Remove(entry);
        if (parent != null && parent != root && !parent.Elements().Any())
        {
            parent.Remove();
        }
    }

    // What the projects the restore left out need: it only keeps entries. False when nothing is to be removed.
    private bool ReadCoverage(List<(string Id, string Bucket)> kept, out HashSet<string> candidates)
    {
        candidates = new(PruneCandidates.Select(z => z.ItemSpec), PackageVersionsFile.Ids);
        if (candidates.Count == 0)
        {
            return false;
        }

        if (CoverageFile.Length == 0)
        {
            return true;
        }

        try
        {
            var lines = System.IO.File.Exists(CoverageFile) ? System.IO.File.ReadAllLines(CoverageFile) : [];
            if (lines.Contains("complete|true"))
            {
                foreach (var parts in lines.Select(z => z.Split('|')))
                {
                    switch (parts[0])
                    {
                        case "required" when parts.Length > 6:
                            kept.Add((parts[1], parts[3]));
                            break;
                        case "keep" when parts.Length > 2:
                            kept.Add((parts[1], parts[2]));
                            break;
                        default:
                            break;
                    }
                }

                return true;
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Reported below.
        }

        Log.LogMessage(
            MessageImportance.Normal,
            "Dovetail: not removing {0} from Dovetail.Packages.props: a project under {1} could not be evaluated.",
            string.Join(", ", candidates),
            ScanDirectory
        );
        return false;
    }

    // File-based apps (dotnet run app.cs) never take part in a restore of a solution: keep the entries a Dovetail one gets. A folder or
    // file that can't be read, or anything else that goes wrong here, only means nothing is removed: the adds and raises still happen.
    private bool ScanFileBasedApps(List<(string Id, string Bucket)> kept)
    {
        if (ScanDirectory.Length == 0 || !Directory.Exists(ScanDirectory))
        {
            return true;
        }

        try
        {
            foreach (var source in PackageVersionsFile.WalkDirectories(ScanDirectory).SelectMany(z => Directory.EnumerateFiles(z, "*.cs")))
            {
                string? sdk = null, targetFramework = null, openTelemetry = null, consoleApp = null;
                foreach (var raw in System.IO.File.ReadLines(source).Take(100))
                {
                    var text = raw.Trim();
                    if (text.Length == 0 || text.StartsWith("//", StringComparison.Ordinal) || text.StartsWith("#!", StringComparison.Ordinal))
                    {
                        continue;
                    }

                    if (!text.StartsWith("#:", StringComparison.Ordinal))
                    {
                        break;
                    }

                    var directive = Directive.Match(text);
                    if (!directive.Success)
                    {
                        continue;
                    }

                    var kind = directive.Groups[1].Value;
                    var name = directive.Groups[2].Value;
                    var value = directive.Groups[3].Value;
                    if (kind == "sdk" && name.StartsWith("Joinery.Dovetail.Sdk", StringComparison.OrdinalIgnoreCase))
                    {
                        sdk = name;
                    }

                    if (kind != "property")
                    {
                        continue;
                    }

                    switch (name)
                    {
                        case "TargetFramework":
                            targetFramework = value;
                            break;
                        case "DovetailEnableOpenTelemetry":
                            openTelemetry = value;
                            break;
                        case "DovetailConsoleApp":
                            consoleApp = value;
                            break;
                        default:
                            break;
                    }
                }

                if (sdk == null)
                {
                    continue;
                }

                var major = TargetFrameworkMajor.Match(targetFramework ?? "");
                var bucket = !major.Success ? "any" : int.Parse(major.Groups[1].Value) >= 11 ? "net11.0" : "net10.0";
                Log.LogMessage(MessageImportance.Low, "Dovetail: {0} is a file-based app on {1}: its entries stay in Dovetail.Packages.props.", source, sdk);
                if (!OtherHosts.Any(z => sdk.EndsWith(z, StringComparison.OrdinalIgnoreCase)))
                {
                    kept.Add(("Microsoft.Extensions.Hosting", bucket));
                    if (!string.Equals(openTelemetry, "false", StringComparison.OrdinalIgnoreCase))
                    {
                        kept.Add(("OpenTelemetry.Extensions.Hosting", bucket));
                    }
                }

                if (sdk.EndsWith(".Console", StringComparison.OrdinalIgnoreCase) && !string.Equals(consoleApp, "false", StringComparison.OrdinalIgnoreCase))
                {
                    kept.Add(("ConsoleAppFramework", "any"));
                }

                if (sdk.EndsWith(".ModularPipelines", StringComparison.OrdinalIgnoreCase))
                {
                    kept.Add(("ModularPipelines", "any"));
                }
            }

            return true;
        }
        catch (Exception exception)
        {
            Log.LogMessage(
                MessageImportance.Normal,
                "Dovetail: not removing entries from Dovetail.Packages.props: could not read the file-based apps under {0} ({1}).",
                ScanDirectory,
                exception.Message
            );
            return false;
        }
    }

    private sealed class Requirement(string id, bool perTargetFramework, string bucket, string sdkVersion, string net10Version, string net11Version)
    {
        public string Id { get; } = id;
        public bool PerTargetFramework { get; } = perTargetFramework;
        public string Bucket { get; } = bucket;
        public string SdkVersion { get; } = sdkVersion;
        public string Net10Version { get; } = net10Version;
        public string Net11Version { get; } = net11Version;
    }
}

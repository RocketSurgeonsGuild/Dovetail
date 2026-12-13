// The MSBuild task behind DependencyFloor.targets, which explains what it is for. MSBuild compiles this file itself (RoslynCodeTaskFactory,
// against netstandard2.0), so it is not part of any project and can only use what netstandard2.0 has: no System.Text.Json, no NuGet.Versioning.

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.Serialization.Json;
using System.Xml;
using System.Xml.Linq;
using Microsoft.Build.Framework;
using Task = Microsoft.Build.Utilities.Task;

public class DovetailApplyDependencyFloor : Task
{
    [Required]
    public ITaskItem[] Packages { get; set; }

    [Required]
    public string AssetsFile { get; set; }

    [Required]
    public ITaskItem[] FloorPackages { get; set; }

    public override bool Execute()
    {
        var floorPackages = new HashSet<string>(FloorPackages.Select(z => z.ItemSpec), StringComparer.OrdinalIgnoreCase);

        // project.assets.json read as XML: a property whose name is not a valid XML name ("Tomlyn/2.10.1") becomes an element with the
        // name in its "item" attribute, see Key.
        XElement assets;
        using (var reader = JsonReaderWriterFactory.CreateJsonReader(File.ReadAllBytes(AssetsFile), XmlDictionaryReaderQuotas.Max))
        {
            assets = XElement.Load(reader);
        }

        var floorsByTargetFramework = new Dictionary<string, Dictionary<string, Version>>(StringComparer.OrdinalIgnoreCase);
        foreach (var package in Packages.Select(z => z.ItemSpec))
        {
            XDocument nuspec;
            string nuspecName;
            using (var archive = ZipFile.OpenRead(package))
            {
                var entry = archive.Entries.Single(IsNuspec);
                nuspecName = entry.FullName;
                using (var stream = entry.Open())
                {
                    nuspec = XDocument.Load(stream);
                }
            }

            var changed = false;
            foreach (var group in nuspec.Descendants().Where(z => z.Name.LocalName == "group" && z.Parent.Name.LocalName == "dependencies"))
            {
                var targetFramework = (string)group.Attribute("targetFramework") ?? "";
                Dictionary<string, Version> floors;
                if (!floorsByTargetFramework.TryGetValue(targetFramework, out floors))
                {
                    floorsByTargetFramework[targetFramework] = floors = GetFloors(assets, targetFramework, floorPackages);
                }

                foreach (var dependency in group.Elements().Where(z => z.Name.LocalName == "dependency"))
                {
                    var id = (string)dependency.Attribute("id") ?? "";
                    var version = (string)dependency.Attribute("version") ?? "";
                    Version floor;
                    Version current;
                    // A plain version is a minimum. Anything else (a range, a prerelease) is left as it was packed.
                    if (!floors.TryGetValue(id, out floor) || !Version.TryParse(version, out current) || floor >= current)
                    {
                        continue;
                    }

                    dependency.SetAttributeValue("version", floor.ToString(3));
                    changed = true;
                    Log.LogMessage(
                        MessageImportance.High,
                        "{0}: {1} {2} -> {3} ({4})",
                        Path.GetFileName(package),
                        id,
                        version,
                        floor.ToString(3),
                        targetFramework
                    );
                }
            }

            if (!changed)
            {
                continue;
            }

            using (var archive = ZipFile.Open(package, ZipArchiveMode.Update))
            using (var stream = archive.GetEntry(nuspecName).Open())
            {
                stream.SetLength(0);
                nuspec.Save(stream);
            }
        }

        return !Log.HasLoggedErrors;
    }

    private static bool IsNuspec(ZipArchiveEntry entry)
    {
        return entry.FullName.IndexOf('/') < 0 && entry.FullName.EndsWith(".nuspec", StringComparison.OrdinalIgnoreCase);
    }

    // The lowest version of each floor package that the rest of the restore graph for this target framework allows.
    private static Dictionary<string, Version> GetFloors(XElement assets, string targetFramework, HashSet<string> floorPackages)
    {
        var floors = new Dictionary<string, Version>(StringComparer.OrdinalIgnoreCase);
        var targets = assets.Element("targets");
        var target = targets == null ? null : targets.Elements().FirstOrDefault(z => string.Equals(Key(z), targetFramework, StringComparison.OrdinalIgnoreCase));
        if (target == null)
        {
            return floors;
        }

        var libraries = target.Elements().Select(z => new Library(z)).ToList();

        // Every floor package in the graph starts at x.0.0, whether or not this project references it directly: one that only arrives
        // through another floor package, or through a project reference (packed with floors of its own), is at its floor as well.
        var resolved = new Dictionary<string, Version>(StringComparer.OrdinalIgnoreCase);
        foreach (var library in libraries.Where(z => z.Type == "package" && floorPackages.Contains(z.Id) && z.Version != null))
        {
            resolved[library.Id] = library.Version;
            floors[library.Id] = new Version(library.Version.Major, 0, 0);
        }

        // What every other package asks for is taken as written. A project reference is skipped: what it asks for is what its own
        // Directory.Packages.props version was, and what it really needs is the rest of this same graph.
        foreach (var library in libraries.Where(z => z.Type == "package" && !floors.ContainsKey(z.Id)))
        {
            foreach (var dependency in library.Dependencies.Where(z => floors.ContainsKey(z.Key)))
            {
                Raise(floors, dependency.Key, dependency.Value);
            }
        }

        // A floor package raised above x.0.0 raises the floor packages it depends on with it: they version together, so one that asks
        // for its own version of another is taken to do so at any version.
        bool raised;
        do
        {
            raised = false;
            foreach (var library in libraries.Where(z => z.Type == "package" && floors.ContainsKey(z.Id)))
            {
                foreach (var dependency in library.Dependencies.Where(z => floors.ContainsKey(z.Key)))
                {
                    raised |= Raise(floors, dependency.Key, dependency.Value == resolved[library.Id] ? floors[library.Id] : dependency.Value);
                }
            }
        } while (raised);

        return floors;
    }

    private static bool Raise(Dictionary<string, Version> floors, string id, Version minimum)
    {
        if (minimum == null || minimum <= floors[id])
        {
            return false;
        }

        floors[id] = minimum;
        return true;
    }

    private static string Key(XElement element)
    {
        return (string)element.Attribute("item") ?? element.Name.LocalName;
    }

    // The minimum of "10.0.6", "[10.0.6, )" or "[10.0.6]"; a prerelease counts as its release, which can only raise a floor.
    private static Version ParseMinimum(string range)
    {
        var text = (range ?? "").TrimStart('[', '(').Split(',', ']', ')')[0].Split('-', '+')[0].Trim();
        Version version;
        return Version.TryParse(text, out version) ? new Version(version.Major, version.Minor, Math.Max(version.Build, 0)) : null;
    }

    private sealed class Library
    {
        public Library(XElement element)
        {
            var name = Key(element).Split('/');
            Id = name[0];
            Version = name.Length > 1 ? ParseMinimum(name[1]) : null;
            Type = (string)element.Element("type");
            var dependencies = element.Element("dependencies");
            Dependencies = dependencies == null
                ? new List<KeyValuePair<string, Version>>()
                : dependencies.Elements().Select(z => new KeyValuePair<string, Version>(Key(z), ParseMinimum(z.Value))).ToList();
        }

        public string Id { get; private set; }
        public Version Version { get; private set; }
        public string Type { get; private set; }
        public List<KeyValuePair<string, Version>> Dependencies { get; private set; }
    }
}

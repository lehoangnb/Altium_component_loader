using System.Text.RegularExpressions;
using PartLoader.Core.Altium;

namespace PartLoader.Core.Sources;

/// <summary>A part in a library that another loader made.</summary>
/// <param name="Footprint">The name its symbol gives, also when the footprint is not in PcbLib.</param>
/// <param name="SchLib">Path of the file that has the symbol.</param>
/// <param name="PcbLib">Path of the file that goes with it, or null.</param>
public sealed record OldPart(string Name, string Manufacturer, string Description, string Source, string Footprint, bool HasFootprint, string SchLib, string? PcbLib);

/// <summary>
/// The libraries of older loaders. SamacSys keeps all parts in SamacSys.SchLib and SamacSys.PcbLib; the SnapEDA plugin
/// has a pair of files for every part. Both are only read.
/// </summary>
public static class OldLibrary
{
    /// <summary>The source of a part whose loader is not known. Libraries keep this very text; <see cref="SourceName"/> is for the user.</summary>
    const string Unknown = "Thư viện cũ";

    public static string SourceName(string source) => source == Unknown ? T("Old library", Unknown) : source;

    /// <summary>Those of these folders, and of the places where the loaders are installed by default, that have libraries.</summary>
    /// <param name="scriptFolders">See <see cref="Bridge.AltiumMenu.ScriptFolders"/>.</param>
    public static List<string> Find(IEnumerable<string> scriptFolders)
    {
        static string In(Environment.SpecialFolder folder, string name) => Path.Combine(Environment.GetFolderPath(folder), name);
        return scriptFolders.Concat([@"D:\AltiumLL", @"C:\AltiumLL", In(Environment.SpecialFolder.MyDocuments, "AltiumLL"), In(Environment.SpecialFolder.CommonDocuments, "SnapEDA Altium Plugin")])
            .Select(f => Directory.Exists(Path.Combine(f, "libraries")) ? Path.Combine(f, "libraries") : f) // SnapEDA; next to it are only templates
            .Distinct(StringComparer.OrdinalIgnoreCase).Where(f => SchLibs(f).Any()).ToList();
    }

    /// <summary>Symbol libraries in the folder and below it, without the copies that Altium and the loaders keep.</summary>
    static IEnumerable<string> SchLibs(string folder)
    {
        string[] files, folders;
        try { (files, folders) = (Directory.GetFiles(folder, "*.SchLib"), Directory.GetDirectories(folder)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return []; }
        return files.Concat(folders.Where(d => !Regex.IsMatch(Path.GetFileName(d), @"^(\..*|__.*|History|Temp|Backup.*)$", RegexOptions.IgnoreCase)).SelectMany(SchLibs));
    }

    /// <summary>All parts in the folder, those in the newest files first.</summary>
    /// <param name="own">The library folder of PartLoader, which is left out.</param>
    /// <returns>The parts, and the files that could not be read.</returns>
    public static (List<OldPart> Parts, List<string> Damaged) Read(string folder, string own)
    {
        var (parts, damaged) = (new List<OldPart>(), new List<string>());
        var ownStart = Path.GetFullPath(own).TrimEnd('\\') + "\\";
        foreach (var file in SchLibs(folder).Where(f => !Path.GetFullPath(f).StartsWith(ownStart, StringComparison.OrdinalIgnoreCase)).OrderByDescending(File.GetLastWriteTimeUtc))
        {
            try
            {
                var pcb = Companion(file);
                var footprints = new HashSet<string>(pcb == null ? [] : PcbLib.Read(File.ReadAllBytes(pcb)).Select(f => PcbLib.SafeName(f.Name)), StringComparer.OrdinalIgnoreCase);
                foreach (var s in SchLib.Read(File.ReadAllBytes(file)).Where(s => s.Name != "" && (s.Pins.Count > 0 || s.Footprint != ""))) // not the blank one of a new library
                {
                    var (maker, source) = Origin(s);
                    parts.Add(new(s.Name, maker, s.Description.Trim(), source, s.Footprint, s.Footprint != "" && footprints.Contains(PcbLib.SafeName(s.Footprint)), file, pcb));
                }
            }
            catch (Exception e) when (e is PartException or IOException or UnauthorizedAccessException) { damaged.Add(file); }
        }
        return (parts, damaged);
    }

    /// <summary>The footprint library of the same name, or else the only one next to an only symbol library.</summary>
    static string? Companion(string schLib)
    {
        var same = Path.ChangeExtension(schLib, ".PcbLib");
        if (File.Exists(same)) return same;
        var folder = Path.GetDirectoryName(schLib)!;
        var others = Directory.GetFiles(folder, "*.PcbLib");
        return others.Length == 1 && Directory.GetFiles(folder, "*.SchLib").Length == 1 ? others[0] : null;
    }

    static (string Manufacturer, string Source) Origin(Symbol symbol)
    {
        string? Parameter(string key) => symbol.Parameters.Where(p => p.Key.Equals(key, StringComparison.OrdinalIgnoreCase)).Select(p => p.Value.Trim()).FirstOrDefault();
        if (Parameter("Manufacturer_Name") is { } samacSys) return (samacSys, "SamacSys");
        if (Parameter("MF") is not { } maker) return (Parameter("Manufacturer") ?? "", Unknown);
        // Some versions of the plugin wrote {'manufacturer': u'Taiwan Semiconductor'}.
        var inner = Regex.Match(maker, @"^\{.*'manufacturer':\s*u?['""](.*)['""]\s*\}$");
        return (inner.Success ? inner.Groups[1].Value : maker == "None" ? "" : maker, "SnapEDA");
    }
}

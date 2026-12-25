using System.Text;
using System.Text.RegularExpressions;

namespace PartLoader.Core.Bridge;

/// <summary>
/// The PartLoader button in Altium's menus. Altium keeps the user's menu changes in DXP.RCS, one per installed version,
/// reads it when starting and writes it when closing; so it may only be changed while Altium is closed.
/// </summary>
public sealed class AltiumMenu(string altiumData, Func<bool> altiumRunning)
{
    const string Id = "PartLoader";
    static readonly Encoding Raw = Encoding.GetEncoding(28591);

    /// <summary>Where the button goes: menu, and the entry it stands next to.</summary>
    static readonly (string Menu, string Place)[] Places =
    [
        ("MNNoDocument_File", "RefID0='NoDoc'"),
        ("MNSchematicMenu", "InsertType='After' RefID0='MNSchematic_Help10'"),
        ("MNPCBMenu", "InsertType='After' RefID0='MNPCB_Help10'"),
        ("MNSchematic_Tools10", "RefID0='SchDoc_Tools'"),
        ("MNPCB_Tools10", "RefID0='PcbDoc_Tools'"),
        ("MNSchematic_SchLibMenuTools10", "RefID0='SchLib_Tools'"),
        ("MNPCBLib_Tools10", "RefID0='PcbLib_Tools'"),
    ];

    public static AltiumMenu ForCurrentUser() => new(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Altium"), () => AltiumBridge.IsAltiumRunning);

    /// <summary>The menu file of every Altium version this user has started.</summary>
    public List<string> Files => !Directory.Exists(altiumData) ? [] :
        Directory.GetDirectories(altiumData, "Altium Designer*").Select(d => Path.Combine(d, "DXP.RCS")).ToList();

    public bool IsInstalled(string project) => Files.Count > 0 && Files.All(f => File.Exists(f) && Raw.GetString(File.ReadAllBytes(f)).Contains($"ProjectName={project}|"));

    /// <summary>Folders of all script projects that have a button in the menus. Other loaders are found by theirs.</summary>
    public List<string> ScriptFolders => Files.Where(File.Exists).SelectMany(f => Regex.Matches(Encoding.Default.GetString(File.ReadAllBytes(f)), @"ProjectName=([A-Za-z]:\\[^|'""\r\n]*)\\[^\\|'""\r\n]+\.PrjScr", RegexOptions.IgnoreCase).Cast<Match>().Select(m => m.Groups[1].Value))
        .Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    public void Install(string project, string image)
    {
        if (Files.Count == 0) throw new PartException(T("Altium Designer was not found. Open Altium once, close it, then try again.", "Không tìm thấy Altium Designer. Hãy mở Altium một lần, đóng lại rồi thử lại."));
        ChangeAll(text => Add(text, project, image));
    }

    public void Remove() => ChangeAll(Remove);

    public void RequireClosed()
    {
        if (altiumRunning()) throw new PartException(T("Save your work and close Altium first. Altium overwrites its menu file when it closes, so the button would be lost.", "Hãy lưu việc đang làm và đóng Altium trước. Khi đóng, Altium ghi đè file menu nên nút sẽ bị mất."));
    }

    void ChangeAll(Func<string, string> change)
    {
        RequireClosed();
        // Every file is worked out before the first is written.
        var changes = Files.Select(f =>
        {
            var old = File.Exists(f) ? File.ReadAllBytes(f) : [];
            if (old.Length > 1 && old[0] + old[1] == 0xFF + 0xFE) throw new PartException(T("Altium's menu file has an unsupported format:\n", "File menu của Altium có định dạng chưa hỗ trợ:\n") + f);
            return (File: f, Old: Raw.GetString(old), New: change(Raw.GetString(old)));
        }).Where(c => c.Old != c.New).ToList();
        foreach (var c in changes)
        {
            if (File.Exists(c.File)) File.Copy(c.File, c.File + ".PartLoader.bak", true);
            File.WriteAllBytes(c.File, Raw.GetBytes(c.New));
        }
    }

    public static string Add(string text, string project, string image)
    {
        var b = new StringBuilder(Remove(text));
        if (b.Length > 0 && b[b.Length - 1] != '\n') b.Append("\r\n");
        b.Append($"PL {Id} Command='ScriptingSystem:RunScript' Params='ProjectName={project}|ProcName={AltiumBridge.OpenProcedure}' Caption='PartLoader' Image='{image}' DefaultChecked=0  End\r\n");
        for (var i = 0; i < Places.Length; i++)
            b.Append($"Insertion {Id}_{2 * i + 1} TargetID='{Places[i].Menu}' {Places[i].Place} \r\n    Link {Id}_{2 * i + 2} PLID='{Id}'      End\r\nEnd\r\n");
        return b.ToString();
    }

    /// <summary>Takes out the button and leaves everything else as it was, also when the user moved the button in Altium.</summary>
    public static string Remove(string text)
    {
        text = Regex.Replace(text, $@"^[ \t]*PL {Id} [^\r\n]*(\r?\n|\z)", "", RegexOptions.Multiline);
        return Regex.Replace(text, @"^[ \t]*Insertion [^\r\n]*\r?\n(?<links>([ \t]*Link [^\r\n]*\r?\n)+)[ \t]*End[ \t]*(\r?\n|\z)", m =>
        {
            var links = m.Groups["links"].Value;
            var others = Regex.Replace(links, $@"^[ \t]*Link [^\r\n]*PLID='{Id}'[^\r\n]*\r?\n", "", RegexOptions.Multiline);
            return others == links ? m.Value : others == "" ? "" : m.Value.Replace(links, others);
        }, RegexOptions.Multiline);
    }
}

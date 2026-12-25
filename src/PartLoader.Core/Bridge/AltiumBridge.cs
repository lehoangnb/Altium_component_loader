using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace PartLoader.Core.Bridge;

/// <summary>
/// Makes a running Altium place a part. Starting X2.EXE a second time with a command line hands the command to the
/// running copy, which then runs the script in altium\PartLoader.pas; the part's name travels in a small file.
/// </summary>
public sealed class AltiumBridge(string folder, string app)
{
    const string ScriptName = "PartLoader.pas", ProjectName = "PartLoader.PrjScr";
    string JobPath => Path.Combine(folder, "place.txt");
    string LibrariesPath => Path.Combine(folder, "libraries.txt");
    /// <summary>The script's copy of that list, made when it has added them.</summary>
    string AddedPath => Path.Combine(folder, "added.txt");
    string asked = "";
    public string ProjectPath => Path.Combine(folder, ProjectName);
    public const string OpenProcedure = ScriptName + ">OpenPartLoader";

    /// <summary>Writes the script for this program's present location.</summary>
    public void WriteScript()
    {
        if (!PartStore.IsUsablePath(folder) || !PartStore.IsUsablePath(app))
            throw new PartException(T("Move PartLoader to a folder whose path has no accented letters, for example D:\\PartLoader. Altium cannot run scripts in:\n", "Hãy chuyển PartLoader sang thư mục có đường dẫn không dấu, ví dụ D:\\PartLoader. Altium không chạy được script ở:\n") + folder);
        var text = Resource(ScriptName)
            .Replace("@@NOT_OPENED@@", Quoted(T("Could not open PartLoader: ", "Không mở được PartLoader: ")))
            .Replace("@@NO_SHEET@@", Quoted(T("Open or switch to a schematic (.SchDoc), then place the part again.", "Hãy mở hoặc chuyển sang một bản vẽ schematic (.SchDoc) rồi đặt lại linh kiện.")))
            .Replace("@@NOT_PLACED@@", Quoted(T("Altium could not place this part. Try opening its library with the Open folder button in PartLoader.", "Altium không đặt được linh kiện này. Hãy thử mở thư viện của nó bằng nút Mở thư mục trong PartLoader.")))
            .Replace("@@APP@@", app).Replace("@@JOB@@", JobPath).Replace("@@LIBRARIES@@", LibrariesPath).Replace("@@ADDED@@", AddedPath);
        Directory.CreateDirectory(folder);
        WriteIfChanged(Path.Combine(folder, ScriptName), text, new UTF8Encoding(true)); // the mark makes Altium read it as UTF-8
        WriteIfChanged(ProjectPath, Resource(ProjectName), new UTF8Encoding(false));
    }

    /// <summary>For use between the quotes of a Pascal string.</summary>
    static string Quoted(string text) => text.Replace("'", "''");

    /// <summary>Deletes what this class has written, and the folder if Altium has put nothing else in it.</summary>
    public void DeleteScript()
    {
        if (!Directory.Exists(folder)) return;
        foreach (var f in new[] { Path.Combine(folder, ScriptName), ProjectPath, JobPath, LibrariesPath, AddedPath }) File.Delete(f);
        if (!Directory.EnumerateFileSystemEntries(folder).Any()) Directory.Delete(folder);
    }

    static void WriteIfChanged(string file, string text, Encoding encoding)
    {
        if (!File.Exists(file) || File.ReadAllText(file) != text) File.WriteAllText(file, text, encoding);
    }

    static string Resource(string name)
    {
        using var reader = new StreamReader(typeof(AltiumBridge).Assembly.GetManifestResourceStream(name)!, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    public static bool IsAltiumRunning => WithProcesses(p => p.Length > 0);

    static T WithProcesses<T>(Func<Process[], T> use)
    {
        var all = Process.GetProcessesByName("X2");
        try { return use(all); } finally { foreach (var p in all) p.Dispose(); }
    }

    public static string CommandLine(string project, string procedure) => $"-RScriptingSystem:RunScript(ProjectName=\"{project}\"|ProcName=\"{procedure}\")";

    /// <summary>Names the libraries that the script adds to Altium whenever it runs. Without the script there is nothing to do.</summary>
    public void WriteLibraries(IEnumerable<string> files)
    {
        if (!File.Exists(Path.Combine(folder, ScriptName))) return;
        WriteScript(); // an earlier version's script does not know the list
        WriteIfChanged(LibrariesPath, Lines(files), Encoding.Default);
    }

    static string Lines(IEnumerable<string> files) => string.Concat(files.Select(f => f + "\r\n"));

    /// <summary>Whether the script has added just these. Altium's own list shows it only after Altium was closed.</summary>
    public bool HasAdded(IEnumerable<string> files) => File.Exists(AddedPath) && File.ReadAllText(AddedPath, Encoding.Default) == Lines(files);

    /// <summary>Makes a running Altium add the libraries now. This brings Altium to the front, so it is done once and only when needed.</summary>
    public void AddLibraries(IReadOnlyCollection<string> files)
    {
        var all = string.Join("|", files);
        if (asked == all || HasAdded(files) || FindAltium() is not var (exe, _)) return;
        asked = all;
        WriteScript();
        WriteLibraries(files);
        Run(exe, "AddLibraries");
    }

    /// <summary>The program and main window of the running Altium, or null.</summary>
    static (string Exe, IntPtr Window)? FindAltium() => WithProcesses<(string, IntPtr)?>(all =>
    {
        if (all.FirstOrDefault(x => x.MainWindowHandle != IntPtr.Zero) is not { } p) return null;
        try { return (p.MainModule.FileName, p.MainWindowHandle); }
        catch (Win32Exception e) { throw new PartException(T("Altium is running as administrator. Restart Altium the normal way.", "Altium đang chạy bằng quyền quản trị. Hãy mở lại Altium theo cách thường."), e); }
    });

    void Run(string exe, string procedure) { using (Process.Start(new ProcessStartInfo(exe, CommandLine(ProjectPath, ScriptName + ">" + procedure)) { UseShellExecute = false })) { } }

    /// <summary>Hands the part to Altium, where the user clicks it into place. The script adds the libraries on the way.</summary>
    public void Place(string symbol, string schLib, IReadOnlyCollection<string> libraries)
    {
        if (symbol == "" || !File.Exists(schLib)) throw new PartException(T("This part has no symbol to place in a schematic.", "Linh kiện này không có symbol để đặt vào schematic."));
        var (exe, window) = FindAltium() ?? throw new PartException(T("Open Altium with a schematic, then try again.", "Hãy mở Altium cùng một bản vẽ schematic rồi thử lại."));
        WriteScript();
        WriteLibraries(libraries);
        asked = string.Join("|", libraries); // a second command would disturb the placing
        // Scripts read text files in the Windows code page, and so does this.
        File.WriteAllText(JobPath, symbol + "\r\n" + schLib + "\r\n", Encoding.Default);
        SetForegroundWindow(window);
        Run(exe, "PlacePart");
    }

    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr window);
}

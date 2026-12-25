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
    public string ProjectPath => Path.Combine(folder, ProjectName);
    public const string OpenProcedure = ScriptName + ">OpenPartLoader";

    /// <summary>Writes the script for this program's present location.</summary>
    public void WriteScript()
    {
        if (!PartStore.IsUsablePath(folder) || !PartStore.IsUsablePath(app))
            throw new PartException("Hãy chuyển PartLoader sang thư mục có đường dẫn không dấu, ví dụ D:\\PartLoader. Altium không chạy được script ở:\n" + folder);
        var text = Resource(ScriptName).Replace("@@APP@@", app).Replace("@@JOB@@", JobPath);
        Directory.CreateDirectory(folder);
        WriteIfChanged(Path.Combine(folder, ScriptName), text, new UTF8Encoding(true)); // the mark makes Altium read it as UTF-8
        WriteIfChanged(ProjectPath, Resource(ProjectName), new UTF8Encoding(false));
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

    /// <summary>Hands the part to Altium, where the user clicks it into place.</summary>
    public void Place(string symbol, string schLib)
    {
        if (symbol == "" || !File.Exists(schLib)) throw new PartException("Linh kiện này không có symbol để đặt vào schematic.");
        var (exe, window) = WithProcesses(all =>
        {
            var p = all.FirstOrDefault(x => x.MainWindowHandle != IntPtr.Zero) ?? throw new PartException("Hãy mở Altium cùng một bản vẽ schematic rồi thử lại.");
            try { return (p.MainModule.FileName, p.MainWindowHandle); }
            catch (Win32Exception e) { throw new PartException("Altium đang chạy bằng quyền quản trị. Hãy mở lại Altium theo cách thường.", e); }
        });
        WriteScript();
        // Scripts read text files in the Windows code page, and so does this.
        File.WriteAllText(JobPath, symbol + "\r\n" + schLib + "\r\n", Encoding.Default);
        SetForegroundWindow(window);
        using (Process.Start(new ProcessStartInfo(exe, CommandLine(ProjectPath, ScriptName + ">PlacePart")) { UseShellExecute = false })) { }
    }

    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr window);
}

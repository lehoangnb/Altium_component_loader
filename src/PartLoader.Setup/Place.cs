using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using Microsoft.Win32;
using PartLoader.Core;
using PartLoader.Core.Bridge;

namespace PartLoader.Setup;

/// <summary>What Windows knows about the program: the entry in its list of apps, and the shortcuts. All of it is for this user only.</summary>
sealed class Place(string? data)
{
    const string Uninstaller = "Uninstall.exe";
    readonly string key = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\PartLoader" + (data == null ? "" : ".Test");

    public Installation Installation { get; } = data == null
        ? new(Settings.DefaultFile, AltiumMenu.ForCurrentUser(), AltiumLibraries.ForCurrentUser(), IsAppRunning)
        : new(Path.Combine(data, "settings.json"), new(Path.Combine(data, "Altium"), () => AltiumBridge.IsAltiumRunning), new(@"Software\PartLoader.Test\Altium", () => AltiumBridge.IsAltiumRunning), IsAppRunning);

    /// <summary>Follows the program's name on a command line.</summary>
    public string Arguments => data == null ? "" : $"--data \"{data}\"";

    string StartMenu => Shortcut(Environment.SpecialFolder.Programs);
    string Desktop => Shortcut(Environment.SpecialFolder.DesktopDirectory);
    string Shortcut(Environment.SpecialFolder folder) => Path.Combine(data == null ? Environment.GetFolderPath(folder) : Path.Combine(data, folder.ToString()), "PartLoader.lnk");

    public string? InstalledFolder { get { using var k = Registry.CurrentUser.OpenSubKey(key); return k?.GetValue("InstallLocation") as string; } }

    static bool IsAppRunning()
    {
        var all = Process.GetProcessesByName("PartLoader");
        foreach (var p in all) p.Dispose();
        return all.Length > 0;
    }

    public void Register(string folder, bool desktop)
    {
        var (app, uninstaller) = (Path.Combine(folder, Installation.AppName), Path.Combine(folder, Uninstaller));
        if (!uninstaller.Equals(Application.ExecutablePath, StringComparison.OrdinalIgnoreCase)) File.Copy(Application.ExecutablePath, uninstaller, true);
        WriteShortcut(StartMenu, app);
        if (desktop) WriteShortcut(Desktop, app);
        using var k = Registry.CurrentUser.CreateSubKey(key);
        k.SetValue("DisplayName", "PartLoader");
        k.SetValue("DisplayVersion", Application.ProductVersion);
        k.SetValue("DisplayIcon", app);
        k.SetValue("InstallLocation", folder);
        k.SetValue("UninstallString", $"\"{uninstaller}\" --uninstall {Arguments}".TrimEnd());
        k.SetValue("EstimatedSize", (int)(Directory.GetFiles(folder, "*.*").Where(f => Path.GetExtension(f).ToLowerInvariant() is ".exe" or ".dll").Sum(f => new FileInfo(f).Length) / 1024));
        k.SetValue("NoModify", 1);
        k.SetValue("NoRepair", 1);
    }

    public void Unregister()
    {
        File.Delete(StartMenu); File.Delete(Desktop);
        Registry.CurrentUser.DeleteSubKey(key, false);
    }

    /// <summary>A program cannot delete itself, so a command does it a moment later. The folder goes only when it is empty.</summary>
    public static void DeleteUninstaller(string folder)
    {
        var command = $"/c \"ping -n 3 127.0.0.1 >nul & del \"{Path.Combine(folder, Uninstaller)}\" & rmdir \"{folder}\"\"";
        using (Process.Start(new ProcessStartInfo("cmd.exe", command) { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Path.GetTempPath() })) { }
    }

    void WriteShortcut(string file, string app)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file));
        var link = (IShellLink)new ShellLink();
        link.SetPath(app);
        link.SetArguments(Arguments);
        link.SetWorkingDirectory(Path.GetDirectoryName(app));
        ((IPersistFile)link).Save(file, true);
    }

    [ComImport, Guid("00021401-0000-0000-C000-000000000046")]
    class ShellLink;

    /// <summary>The methods have to be in the order of the Windows header; those not used here have no parameters.</summary>
    [ComImport, Guid("000214F9-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellLink
    {
        void GetPath(); void GetIDList(); void SetIDList(); void GetDescription(); void SetDescription(); void GetWorkingDirectory();
        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string folder);
        void GetArguments();
        void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string arguments);
        void GetHotkey(); void SetHotkey(); void GetShowCmd(); void SetShowCmd(); void GetIconLocation(); void SetIconLocation(); void SetRelativePath(); void Resolve();
        void SetPath([MarshalAs(UnmanagedType.LPWStr)] string file);
    }
}

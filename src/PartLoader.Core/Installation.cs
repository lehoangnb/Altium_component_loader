using PartLoader.Core.Bridge;

namespace PartLoader.Core;

/// <summary>
/// Puts the program on this computer and takes it off again. A library that exists is only pointed to: nothing here
/// changes, moves or deletes a file of it, also when it is in the same folder as the program. Missing files are made, empty.
/// </summary>
public sealed class Installation(string settingsFile, AltiumMenu menu, AltiumLibraries altiumLibraries, Func<bool> appRunning)
{
    public const string AppName = "PartLoader.exe";

    /// <summary>The library in use, or the usual place for a new one.</summary>
    public string Library => Settings.Load(settingsFile).LibraryFolder;

    /// <summary>The language the user chose before, or the usual one.</summary>
    public string Language => Settings.Load(settingsFile).Language;

    public bool HasAltium => menu.Files.Count > 0;

    /// <summary>Where the program is already, so that it is replaced there; else a folder that needs no administrator.</summary>
    public string SuggestFolder(string? installed)
    {
        var usual = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "PartLoader");
        return menu.ScriptFolders.Select(Path.GetDirectoryName).Prepend(installed).FirstOrDefault(f => !string.IsNullOrEmpty(f) && File.Exists(Path.Combine(f, AppName)))
            ?? (PartStore.IsUsablePath(usual) ? usual : @"C:\PartLoader");
    }

    /// <summary>The path as it is stored, or an error that says which of the folders is meant.</summary>
    public static string CheckFolder(string path, string what)
    {
        path = path.Trim();
        try { if (PartStore.IsUsablePath(path) && Path.GetFullPath(path).TrimEnd('\\') is var full && PartStore.IsUsablePath(full)) return full; }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException) { }
        throw new PartException(what + T(" must be a full path without accented letters or special characters, for example D:\\PartLoader.", " phải là đường dẫn đầy đủ, không dấu và không có ký tự đặc biệt, ví dụ D:\\PartLoader."));
    }

    /// <param name="files">The program: names and contents.</param>
    public void Install(string folder, string library, IReadOnlyDictionary<string, byte[]> files, bool addButton)
    {
        (folder, library) = (CheckFolder(folder, T("The program folder", "Thư mục cài đặt")), CheckFolder(library, T("The library folder", "Thư mục thư viện")));
        RequireClosed();
        var bridge = Bridge(folder);
        addButton &= !menu.IsInstalled(bridge.ProjectPath); // then nothing has to change, and Altium may stay open
        if (addButton) menu.RequireClosed();

        Write(library, () => Directory.CreateDirectory(library));
        Write(folder, () =>
        {
            Directory.CreateDirectory(folder);
            foreach (var f in files) File.WriteAllBytes(Path.Combine(folder, f.Key), f.Value);
            bridge.WriteScript();
        });
        var store = new PartStore(library);
        store.Create();
        var settings = Settings.Load(settingsFile);
        settings.LibraryFolder = library;
        settings.Language = Texts.Language;
        settings.Save(settingsFile);
        if (settings.AddToAltium)
        {
            var libraries = store.Libraries;
            Write(folder, () => bridge.WriteLibraries(libraries));
            altiumLibraries.Add(libraries); // in an open Altium the program or its button does it later
        }
        if (addButton) menu.Install(bridge.ProjectPath, Path.Combine(folder, "button.png"));
    }

    /// <summary>Deletes the files that <see cref="Install"/> wrote, by name. The library and the settings stay.</summary>
    public void Uninstall(string folder, IEnumerable<string> files)
    {
        RequireClosed();
        var bridge = Bridge(folder);
        // The button may belong to a copy somewhere else.
        if (menu.ScriptFolders.Contains(Path.GetDirectoryName(bridge.ProjectPath), StringComparer.OrdinalIgnoreCase)) menu.Remove();
        Write(folder, () =>
        {
            bridge.DeleteScript();
            foreach (var f in files) File.Delete(Path.Combine(folder, f));
        });
    }

    static AltiumBridge Bridge(string folder) => new(Path.Combine(folder, "altium"), Path.Combine(folder, AppName));

    void RequireClosed()
    {
        if (appRunning()) throw new PartException(T("PartLoader is open. Close it, then try again.", "PartLoader đang mở. Hãy đóng PartLoader rồi thử lại."));
    }

    static void Write(string folder, Action action)
    {
        try { action(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { throw new PartException(T($"Could not write to {folder}. Choose another folder, or close the program that is using this one.\n\n{e.Message}", $"Không ghi được vào {folder}. Hãy chọn thư mục khác hoặc đóng chương trình đang dùng thư mục này.\n\n{e.Message}"), e); }
    }
}

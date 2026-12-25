using Microsoft.Win32;

namespace PartLoader.Core.Bridge;

/// <summary>
/// Altium's list of Installed Libraries. It is in the registry, once per installed version, and Altium reads it when
/// starting; so it is only changed here while Altium is closed. In a running Altium the script adds the library.
/// </summary>
public sealed class AltiumLibraries(string registry, Func<bool> altiumRunning)
{
    const string List = @"DesignExplorer\Preferences\IntegratedLibrary\Loaded Libraries";

    public static AltiumLibraries ForCurrentUser() => new(@"Software\Altium", () => AltiumBridge.IsAltiumRunning);

    /// <summary>Puts the files at the end of the list where they are missing. Returns false when that has to wait because Altium is open.</summary>
    public bool Add(IReadOnlyCollection<string> files)
    {
        using var root = Registry.CurrentUser.OpenSubKey(registry);
        foreach (var version in root?.GetSubKeyNames().Where(n => n.StartsWith("Altium Designer", StringComparison.OrdinalIgnoreCase)) ?? [])
        {
            // A version that was never started has no list yet. Making one could keep Altium from adding its own libraries.
            using var list = root!.OpenSubKey(version + "\\" + List);
            if (list == null) continue;
            var count = 0;
            var known = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (; list.GetValue("Library" + count) is string file; count++) known.Add(file);
            var missing = files.Where(f => !known.Contains(f) && !known.Any(k => Environment.ExpandEnvironmentVariables(k).Equals(f, StringComparison.OrdinalIgnoreCase))).ToList();
            if (missing.Count == 0) continue;
            if (altiumRunning()) return false;
            using var write = Registry.CurrentUser.OpenSubKey($@"{registry}\{version}\{List}", true)!;
            foreach (var file in missing)
            {
                write.SetValue("LibraryRelativePath" + count, file);
                write.SetValue("LibraryActivated" + count, "1");
                write.SetValue("LibraryViewSettings" + count, "");
                write.SetValue("Library" + count++, file); // last, because this one makes the entry count
            }
        }
        return true;
    }
}

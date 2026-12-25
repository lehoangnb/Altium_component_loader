using Microsoft.Win32;
using PartLoader.Core.Bridge;

namespace PartLoader.Tests;

public sealed class AltiumLibrariesTests : IDisposable
{
    const string List = @"\DesignExplorer\Preferences\IntegratedLibrary\Loaded Libraries";
    readonly string root = @"Software\PartLoader.Tests\" + Guid.NewGuid().ToString("N");
    static readonly string[] Files = [@"D:\Lib\PartLoader.SchLib", @"D:\Lib\PartLoader.PcbLib"];

    public void Dispose() => Registry.CurrentUser.DeleteSubKeyTree(root, false);

    void Listed(string version, params string[] files)
    {
        using var k = Registry.CurrentUser.CreateSubKey($@"{root}\{version}{List}");
        for (var i = 0; i < files.Length; i++) k.SetValue("Library" + i, files[i]);
    }

    string?[] Values(string version, string name)
    {
        using var k = Registry.CurrentUser.OpenSubKey($@"{root}\{version}{List}");
        return Enumerable.Range(0, 20).Select(i => k?.GetValue(name + i) as string).TakeWhile(v => v != null).ToArray();
    }

    [Fact]
    public void Libraries_go_to_the_end_of_every_list_once()
    {
        Listed("Altium Designer {1}", @"C:\a.IntLib", @"d:\lib\partloader.schlib");
        Listed("Altium Designer {2}");
        var libraries = new AltiumLibraries(root, () => false);
        Assert.True(libraries.Add(Files)); Assert.True(libraries.Add(Files));
        Assert.Equal([@"C:\a.IntLib", @"d:\lib\partloader.schlib", Files[1]], Values("Altium Designer {1}", "Library"));
        Assert.Equal(Files, Values("Altium Designer {2}", "Library"));
        Assert.Equal(Files, Values("Altium Designer {2}", "LibraryRelativePath"));
        Assert.Equal(["1", "1"], Values("Altium Designer {2}", "LibraryActivated"));
    }

    [Fact]
    public void Altium_may_have_put_a_name_for_a_folder_in_the_path()
    {
        Listed("Altium Designer {1}", @"%UserProfile%\Documents\PartLoader\PartLoader.SchLib");
        Assert.True(new AltiumLibraries(root, () => true).Add([Environment.ExpandEnvironmentVariables(@"%USERPROFILE%\Documents\PartLoader\PartLoader.SchLib")]));
        Assert.Single(Values("Altium Designer {1}", "Library"));
    }

    [Fact]
    public void Nothing_is_written_while_Altium_is_open_or_was_never_started()
    {
        Listed("Altium Designer {1}", @"C:\a.IntLib");
        Assert.False(new AltiumLibraries(root, () => true).Add(Files));
        Assert.Equal([@"C:\a.IntLib"], Values("Altium Designer {1}", "Library"));
        Registry.CurrentUser.CreateSubKey(root + @"\Altium Designer {new}").Dispose();
        Assert.True(new AltiumLibraries(root, () => false).Add(Files));
        Assert.Empty(Values("Altium Designer {new}", "Library"));
        Assert.True(new AltiumLibraries(root + "none", () => false).Add(Files));
    }
}

using PartLoader.Core;
using PartLoader.Core.Bridge;

namespace PartLoader.Tests;

public class InstallationTests : WithFolder
{
    static readonly Dictionary<string, byte[]> Program = new() { ["PartLoader.exe"] = [1], ["PartLoader.Core.dll"] = [2], ["button.png"] = [3] };
    bool appRunning, altiumRunning;
    string SettingsFile => At("settings.json");
    string App => At("app");
    AltiumMenu Menu => new(At("Altium"), () => altiumRunning);
    Installation Installation => new(SettingsFile, Menu, new(@"Software\PartLoader.Tests\none", () => altiumRunning), () => appRunning);

    string AddAltium()
    {
        var file = At(@"Altium\Altium Designer {1}\DXP.RCS");
        Directory.CreateDirectory(Path.GetDirectoryName(file)); File.WriteAllText(file, "Tree Mine End\r\n");
        return file;
    }

    /// <summary>Every file with its content and time, to see that nothing was written.</summary>
    static string[] State(string folder) => Directory.GetFiles(folder, "*", SearchOption.AllDirectories).OrderBy(f => f)
        .Select(f => $"{f}|{Convert.ToBase64String(File.ReadAllBytes(f))}|{File.GetLastWriteTimeUtc(f).Ticks}").ToArray();

    [Theory]
    [InlineData("library")]
    [InlineData("app")] // the same folder as the program
    public void A_library_that_exists_is_never_changed(string name)
    {
        var library = At(name);
        Directory.CreateDirectory(Path.Combine(library, "OLDPART"));
        foreach (var f in new[] { "PartLoader.SchLib", "PartLoader.PcbLib", "PartLoader.json", "PartLoader.SchLib.bak", "Other.SchLib", @"OLDPART\part.json" })
        {
            File.WriteAllText(Path.Combine(library, f), "mine: " + f);
            File.SetLastWriteTimeUtc(Path.Combine(library, f), new DateTime(2020, 1, 2, 3, 4, 5, DateTimeKind.Utc));
        }
        var before = State(library);

        Installation.Install(App, library, Program, false);
        Installation.Install(App, library, Program, false); // an update
        Assert.Empty(before.Except(State(library)));
        Assert.Equal(library, Settings.Load(SettingsFile).LibraryFolder);

        Installation.Uninstall(App, Program.Keys);
        Assert.Equal(before, State(library));
    }

    [Fact]
    public void A_new_library_folder_is_made_and_the_other_settings_stay()
    {
        new Settings { Email = "a@b.c", Password = "secret", Proxy = "host:1", LibraryFolder = At("old"), AltiumStyle = false }.Save(SettingsFile);
        Assert.Equal(At("old"), Installation.Library);
        Installation.Install(App, At(@"new\library") + "\\", Program, false);
        Assert.Equal(["PartLoader.PcbLib", "PartLoader.SchLib"], Directory.GetFileSystemEntries(At(@"new\library")).Select(Path.GetFileName).OrderBy(f => f, StringComparer.Ordinal));
        Assert.Empty(new PartStore(At(@"new\library")).List());
        var s = Settings.Load(SettingsFile);
        Assert.Equal(("a@b.c", "secret", "host:1", At(@"new\library"), false), (s.Email, s.Password, s.Proxy, s.LibraryFolder, s.AltiumStyle));
    }

    [Fact]
    public void Button_comes_and_goes_with_the_program()
    {
        var file = AddAltium();
        var before = File.ReadAllText(file);
        Installation.Install(App, At("library"), Program, true);
        Assert.True(Menu.IsInstalled(Path.Combine(App, "altium", "PartLoader.PrjScr")));
        Assert.Contains(Path.Combine(App, "PartLoader.exe"), File.ReadAllText(Path.Combine(App, "altium", "PartLoader.pas")));
        Assert.Equal(App, Installation.SuggestFolder(null)); // found by its button

        altiumRunning = true;
        Installation.Install(App, At("library"), Program, true); // the button is there, so Altium may stay open
        Assert.Throws<PartException>(() => Installation.Uninstall(App, Program.Keys));
        Assert.True(File.Exists(Path.Combine(App, "PartLoader.exe")));

        altiumRunning = false;
        Installation.Uninstall(App, Program.Keys);
        Assert.Equal(before, File.ReadAllText(file));
        Assert.Empty(Directory.GetFileSystemEntries(App));
    }

    [Fact]
    public void Script_is_told_which_libraries_to_add()
    {
        var list = Path.Combine(App, "altium", "libraries.txt");
        Installation.Install(App, At("library"), Program, false);
        Assert.Equal(At(@"library\PartLoader.SchLib") + "\r\n" + At(@"library\PartLoader.PcbLib") + "\r\n", File.ReadAllText(list)); // also when the library is new

        var bridge = new AltiumBridge(Path.GetDirectoryName(list), Path.Combine(App, "PartLoader.exe"));
        string[] files = [At(@"library\PartLoader.SchLib"), At(@"library\PartLoader.PcbLib")];
        Assert.False(bridge.HasAdded(files));
        File.Copy(list, Path.Combine(App, "altium", "added.txt")); // as the script does
        Assert.True(bridge.HasAdded(files)); Assert.False(bridge.HasAdded([files[0]]));
        bridge.WriteLibraries([]);
        Assert.Equal("", File.ReadAllText(list));

        Installation.Uninstall(App, Program.Keys);
        Assert.Empty(Directory.GetFileSystemEntries(App));
        new Settings { AddToAltium = false }.Save(SettingsFile);
        Installation.Install(App, At("library"), Program, false);
        Assert.False(File.Exists(list));
    }

    [Fact]
    public void Button_of_another_copy_stays()
    {
        var file = AddAltium();
        Menu.Install(@"D:\Other\altium\PartLoader.PrjScr", "b.png");
        var before = File.ReadAllText(file);
        Installation.Install(App, At("library"), Program, false);
        Installation.Uninstall(App, Program.Keys);
        Assert.Equal(before, File.ReadAllText(file));
    }

    [Fact]
    public void Nothing_is_written_when_it_cannot_be_finished()
    {
        AddAltium();
        altiumRunning = true;
        Assert.Throws<PartException>(() => Installation.Install(App, At("library"), Program, true));
        (altiumRunning, appRunning) = (false, true);
        Assert.Throws<PartException>(() => Installation.Install(App, At("library"), Program, false));
        appRunning = false;
        foreach (var bad in new[] { "", "library", @"D:\Thư viện", @"\\server\share", @"D:\a:b", @"D:\\" })
        {
            Assert.Throws<PartException>(() => Installation.Install(App, bad, Program, false));
            Assert.Throws<PartException>(() => Installation.Install(bad, At("library"), Program, false));
        }
        Assert.False(Directory.Exists(App)); Assert.False(Directory.Exists(At("library"))); Assert.False(File.Exists(SettingsFile));
    }
}

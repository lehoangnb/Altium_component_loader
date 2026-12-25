using System.Text;
using PartLoader.Core;
using PartLoader.Core.Bridge;

namespace PartLoader.Tests;

public class BridgeTests : WithFolder
{
    const string Before = "Tree SchCustom Caption='[Custom]' TopLevel='True'  End\r\nPL AltiumLL Command='x' End\r\nInsertion Fix_1 TargetID='MNSchematicMenu' RefID0='a' \r\n    Link Fix_2 PLID='AltiumLL'      End\r\nEnd\r\n";
    const string Project = @"D:\PartLoader\altium\PartLoader.PrjScr";

    [Fact]
    public void Button_can_be_added_again_and_removed_without_a_trace()
    {
        var once = AltiumMenu.Add(Before, Project, "b.png");
        Assert.StartsWith(Before, once);
        Assert.Contains($"ProjectName={Project}|ProcName=PartLoader.pas>OpenPartLoader'", once);
        Assert.Equal(once, AltiumMenu.Add(once, Project, "b.png"));
        Assert.Equal(Before, AltiumMenu.Remove(once));
    }

    [Fact]
    public void Other_links_in_the_same_place_stay()
    {
        var shared = "Insertion U_1 TargetID='M' RefID0='a' \r\n    Link U_2 PLID='Mine'      End\r\n    Link U_3 PLID='PartLoader'      End\r\nEnd\r\n";
        Assert.Equal("Insertion U_1 TargetID='M' RefID0='a' \r\n    Link U_2 PLID='Mine'      End\r\nEnd\r\n", AltiumMenu.Remove(shared));
    }

    [Fact]
    public void Menu_files_are_changed_only_while_Altium_is_closed()
    {
        var file = At(@"Altium Designer {1}\DXP.RCS");
        Directory.CreateDirectory(Path.GetDirectoryName(file)); File.WriteAllText(file, Before, Encoding.ASCII);
        Assert.Throws<PartException>(() => new AltiumMenu(Folder, () => true).Install(Project, "b.png"));
        Assert.Equal(Before, File.ReadAllText(file));

        var menu = new AltiumMenu(Folder, () => false);
        menu.Install(Project, "b.png");
        Assert.True(menu.IsInstalled(Project)); Assert.False(menu.IsInstalled(@"D:\moved\PartLoader.PrjScr"));
        Assert.Equal(Before, File.ReadAllText(file + ".PartLoader.bak"));
        menu.Remove();
        Assert.Equal(Before, File.ReadAllText(file));
        Assert.Throws<PartException>(() => new AltiumMenu(At("none"), () => false).Install(Project, "b.png"));
    }

    [Fact]
    public void Script_is_written_for_this_folder()
    {
        var bridge = new AltiumBridge(At("altium"), @"D:\PartLoader\PartLoader.exe");
        bridge.WriteScript();
        var bytes = File.ReadAllBytes(At(@"altium\PartLoader.pas"));
        Assert.Equal([0xEF, 0xBB, 0xBF], bytes.Take(3)); // without the mark Altium garbles the Vietnamese messages
        var text = Encoding.UTF8.GetString(bytes);
        Assert.DoesNotContain("@@", text.Substring(text.IndexOf("procedure", StringComparison.Ordinal)));
        Assert.Contains(At(@"altium\place.txt"), text);
        Assert.DoesNotContain("\n", text.Replace("\r\n", ""));
        Assert.True(File.Exists(bridge.ProjectPath));
        Assert.Throws<PartException>(() => new AltiumBridge(@"D:\Tài liệu\altium", @"D:\x.exe").WriteScript());
    }
}

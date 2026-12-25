using System.Text;
using System.Text.RegularExpressions;
using PartLoader.Core;
using PartLoader.Core.Bridge;
using PartLoader.Core.Sources;

namespace PartLoader.Tests;

/// <summary>The language is one for the whole program, so these do not run at the same time as the others.</summary>
[CollectionDefinition("Language", DisableParallelization = true)]
public class LanguageCollection;

[Collection("Language")]
public class LanguageTests : WithFolder, IDisposable
{
    void IDisposable.Dispose() { Texts.Language = Texts.English; Dispose(); }

    [Fact]
    public void English_is_used_until_Vietnamese_is_chosen()
    {
        var file = At("settings.json");
        Assert.Equal("en", Settings.Load(file).Language);
        File.WriteAllText(file, "{\"Email\":\"a@b.c\"}"); // written by a version with one language
        Assert.Equal(("a@b.c", "en"), (Settings.Load(file).Email, Settings.Load(file).Language));
        new Settings { Language = "vi" }.Save(file);
        Assert.Equal("vi", Settings.Load(file).Language);

        foreach (var (language, text) in new[] { ("en", "a"), ("vi", "b"), ("", "a"), (null!, "a"), ("xx", "a") })
        {
            Texts.Language = language;
            Assert.Equal(text, T("a", "b"));
        }
    }

    [Fact]
    public void Messages_follow_the_language()
    {
        string Message() => Assert.Throws<PartException>(() => new Settings { Proxy = "not a proxy" }.CreateProxy()).Message;
        Assert.StartsWith("The proxy address", Message());
        Texts.Language = "vi";
        Assert.StartsWith("Địa chỉ proxy", Message());
        Assert.StartsWith("Linh kiện", LibraryFile.DialogFilter);
        Assert.Equal(("Thư viện cũ", "SnapEDA"), (OldLibrary.SourceName("Thư viện cũ"), OldLibrary.SourceName("SnapEDA")));
        Texts.Language = "en";
        Assert.Equal("Old library", OldLibrary.SourceName("Thư viện cũ")); // libraries made before keep that text
    }

    [Fact]
    public void Script_is_written_again_in_the_new_language()
    {
        var bridge = new AltiumBridge(At("altium"), @"D:\PartLoader\PartLoader.exe");
        string[] Shown() { bridge.WriteScript(); return Regex.Matches(File.ReadAllText(At(@"altium\PartLoader.pas"), Encoding.UTF8), @"ShowMessage\('((?:[^']|'')*)'\);").Cast<Match>().Select(m => m.Groups[1].Value).ToArray(); }
        var english = Shown();
        Assert.Equal(3, english.Length);
        Assert.Equal(@"Could not open PartLoader: D:\PartLoader\PartLoader.exe", english[0]);
        Assert.All(english, m => Assert.DoesNotMatch(@"[^\x00-\x7F]|@@", m));
        Texts.Language = "vi";
        Assert.Equal(@"Không mở được PartLoader: D:\PartLoader\PartLoader.exe", Shown()[0]);
    }

    [Fact]
    public void Installer_hands_its_language_to_the_program()
    {
        var installation = new Installation(At("settings.json"), new(At("Altium"), () => false), new(@"Software\PartLoader.Tests\none", () => false), () => false);
        Assert.Equal("en", installation.Language);
        Texts.Language = "vi";
        installation.Install(At("app"), At("library"), new Dictionary<string, byte[]> { ["PartLoader.exe"] = [1] }, false);
        Assert.Equal("vi", installation.Language);
    }
}

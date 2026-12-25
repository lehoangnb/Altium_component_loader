using System.Collections.Concurrent;
using System.Text;
using PartLoader.Core;
using PartLoader.Core.Sources;

namespace PartLoader.Tests;

public class LibraryFileTests : WithFolder
{
    static byte[] Text(string s) => Encoding.ASCII.GetBytes(s);

    [Fact]
    public void Zip_with_an_integrated_library_is_read()
    {
        var f = LibraryFile.Read(Samples.Zip(At("NE555DR (1).zip"), ("how-to-import.htm", Text("x")), ("NE555DR.IntLib", Samples.IntLibFile(true))));
        Assert.Equal(("NE555DR", "SnapEDA", "Op amp, dual"), (f.Name, f.Source, f.Description));
        Assert.NotNull(f.SchLib); Assert.NotNull(f.PcbLib);
    }

    [Fact]
    public void Separate_libraries_are_read_also_when_only_one_is_there()
    {
        var both = LibraryFile.Read(Samples.Zip(At("a.zip"), ("lib/a.SchLib", Samples.SchLibFile()), ("lib/a.PcbLib", Samples.PcbLibFile())));
        Assert.NotNull(both.SchLib); Assert.NotNull(both.PcbLib);
        Assert.Null(LibraryFile.Read(Samples.Zip(At("b.zip"), ("b.PcbLib", Samples.PcbLibFile()))).SchLib);
        File.WriteAllBytes(At("c.SchLib"), Samples.SchLibFile());
        Assert.Null(LibraryFile.Read(At("c.SchLib")).PcbLib);
    }

    [Theory]
    [InlineData("x.lia", "P-CAD")]
    [InlineData("x.kicad_mod", "định dạng Altium")]
    public void Other_formats_are_explained(string inside, string message) =>
        Assert.Contains(message, Assert.Throws<PartException>(() => LibraryFile.Read(Samples.Zip(At("x.zip"), (inside, Text("x"))))).Message);

    [Fact]
    public void Damaged_files_are_refused()
    {
        File.WriteAllText(At("bad.zip"), "not a zip"); File.WriteAllText(At("bad.IntLib"), "not a library");
        Assert.Throws<PartException>(() => LibraryFile.Read(At("bad.zip")));
        Assert.Throws<PartException>(() => LibraryFile.Read(At("bad.IntLib")));
    }

    [Fact]
    public void Samacsys_downloads_name_their_part()
    {
        var file = Samples.Zip(At("LIB_X.zip"), ("X/X.epw", Text("243610\r\n\r\n")), ("X/Altium/x.SchLib", Samples.SchLibFile()));
        Assert.Equal(new SamacSysTicket("243610", null, "ad"), LibraryFile.ReadTicket(file));
        Assert.False(LibraryFile.HasLibrary(file)); // not taken for a SnapEDA download
        Assert.Equal(new SamacSysTicket(null, "NE555", "rs"), LibraryFile.ParseTicket("mna=TI\nmpn=NE555\npna=rs\n"));
        Assert.Null(LibraryFile.ReadTicket(Samples.Zip(At("s.zip"), ("s.IntLib", Samples.IntLibFile(false)))));
    }

    [Fact]
    public async Task A_finished_download_is_reported_once()
    {
        Samples.Zip(At("old.zip"), ("old.IntLib", Samples.IntLibFile(true)));
        var found = new ConcurrentQueue<string>();
        using var w = new DownloadWatcher(Folder);
        w.Found += f => found.Enqueue(Path.GetFileName(f));
        // As browsers do it: written under another name, then renamed.
        Samples.Zip(At("new.crdownload"), ("n.IntLib", Samples.IntLibFile(true)));
        File.Move(At("new.crdownload"), At("new.zip"));
        Samples.Zip(At("photos.zip"), ("p.jpg", Text("x")));
        for (var i = 0; i < 50 && found.IsEmpty; i++) await Task.Delay(100);
        File.SetAttributes(At("new.zip"), FileAttributes.Archive);
        await Task.Delay(800);
        Assert.Equal(["new.zip"], found);
    }
}

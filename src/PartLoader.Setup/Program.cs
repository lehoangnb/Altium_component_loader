namespace PartLoader.Setup;

static class Program
{
    const string Prefix = "payload/";

    /// <summary>
    /// "--uninstall" takes the program off again; Windows starts the copy in the program's folder that way.
    /// "--data FOLDER" keeps settings, shortcuts and menus in that folder, to try the installer without touching the real ones.
    /// </summary>
    [STAThread]
    static void Main(string[] args)
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        var data = Array.IndexOf(args, "--data") is >= 0 and var i && i + 1 < args.Length ? Path.GetFullPath(args[i + 1]) : null;
        var files = typeof(Program).Assembly.GetManifestResourceNames().Where(n => n.StartsWith(Prefix, StringComparison.Ordinal)).ToDictionary(n => n.Substring(Prefix.Length), Read);
        var place = new Place(data);
        if (args.Contains("--uninstall")) Uninstaller.Run(place, files.Keys);
        else Application.Run(new SetupForm(place, files));
    }

    static byte[] Read(string resource)
    {
        using var s = typeof(Program).Assembly.GetManifestResourceStream(resource);
        using var copy = new MemoryStream();
        s.CopyTo(copy);
        return copy.ToArray();
    }
}

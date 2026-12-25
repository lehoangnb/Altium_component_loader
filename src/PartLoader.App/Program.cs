using System.Runtime.InteropServices;
using PartLoader.Core;

namespace PartLoader.App;

static class Program
{
    /// <summary>
    /// The only argument is "--data FOLDER", which keeps the settings somewhere else; the tests use it.
    /// Altium's button starts the program again each time, and the copy already open then comes to the front.
    /// </summary>
    [STAThread]
    static void Main(string[] args)
    {
        var settingsFile = args.Length == 2 && args[0] == "--data" ? Path.Combine(Path.GetFullPath(args[1]), "settings.json") : Settings.DefaultFile;
        var name = "PartLoader_" + PartFiles.Id(System.Text.Encoding.UTF8.GetBytes(settingsFile.ToLowerInvariant())).Substring(0, 16);
        using var show = new EventWaitHandle(false, EventResetMode.AutoReset, name, out var first);
        if (!first)
        {
            AllowSetForegroundWindow(-1); // this copy was just started by the user and may hand that right over
            show.Set();
            return;
        }
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        using var form = new MainForm(settingsFile);
        var wait = ThreadPool.RegisterWaitForSingleObject(show, (_, _) => { try { form.BeginInvoke(form.ComeToFront); } catch (InvalidOperationException) { } }, null, -1, false);
        Application.Run(form);
        wait.Unregister(null);
    }

    [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(int process);
}

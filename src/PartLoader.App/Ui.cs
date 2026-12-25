using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using PartLoader.Core;

namespace PartLoader.App;

/// <summary>Small helpers shared by the windows.</summary>
static class Ui
{
    public static readonly Font Font = new("Segoe UI", 9f);

    public static Button Button(string text) => new() { Text = text, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new(8, 2, 8, 2), Margin = new(3), UseVisualStyleBackColor = true };

    public static void Warn(IWin32Window owner, string message) => MessageBox.Show(owner, message, "PartLoader", MessageBoxButtons.OK, MessageBoxIcon.Warning);

    /// <summary>Errors a user can meet and act on; anything else is a fault in the program and is not hidden.</summary>
    public static bool IsExpected(Exception e) => e is PartException or IOException or UnauthorizedAccessException or Win32Exception;

    public static void Try(IWin32Window owner, Action action)
    {
        try { action(); }
        catch (Exception e) when (IsExpected(e)) { Warn(owner, e.Message); }
    }

    /// <summary>Opens a web page or a folder with the program the user has chosen for it.</summary>
    public static void Open(string target) { using (Process.Start(new ProcessStartInfo(target) { UseShellExecute = true })) { } }
}

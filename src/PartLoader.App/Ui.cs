using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using PartLoader.Core;

namespace PartLoader.App;

/// <summary>Small helpers shared by the windows.</summary>
static class Ui
{
    public static readonly Font Font = new("Segoe UI", 9f);

    /// <param name="icon">A character of Segoe MDL2 Assets, the icon font that every Windows from 10 on has.</param>
    public static Button Button(char icon, string text) => new() { Text = text, Image = Icon(icon), TextImageRelation = TextImageRelation.ImageBeforeText, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new(8, 2, 8, 2), Margin = new(3), UseVisualStyleBackColor = true };

    /// <summary>Each language in its own words, so that everyone finds theirs.</summary>
    public static ComboBox LanguageBox()
    {
        var box = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 160, Margin = new(3, 5, 3, 3), AccessibleName = "Language / Ngôn ngữ" };
        box.Items.AddRange(["English", "Tiếng Việt"]);
        box.SelectedIndex = Texts.Language == Texts.Vietnamese ? 1 : 0;
        return box;
    }

    public static string ChosenLanguage(ComboBox box) => box.SelectedIndex == 1 ? Texts.Vietnamese : Texts.English;

    static Bitmap Icon(char icon)
    {
        using var screen = Graphics.FromHwnd(IntPtr.Zero);
        var size = (int)Math.Round(16 * screen.DpiX / 96); // the window scales its controls, but not their images
        var image = new Bitmap(size * 5 / 4, size); // with a gap before the text
        using var g = Graphics.FromImage(image);
        using var font = new Font("Segoe MDL2 Assets", size, GraphicsUnit.Pixel);
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        g.DrawString(icon.ToString(), font, SystemBrushes.HotTrack, 0, 0, StringFormat.GenericTypographic);
        return image;
    }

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

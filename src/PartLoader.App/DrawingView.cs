using System.Drawing;
using System.Drawing.Drawing2D;
using PartLoader.Core;

namespace PartLoader.App;

/// <summary>Shows a symbol, a footprint, a downloaded picture, or a short text when there is nothing to show.</summary>
sealed class DrawingView : Control
{
    static readonly Color Copper = Color.FromArgb(200, 40, 40), Through = Color.FromArgb(150, 150, 150), Silk = Color.FromArgb(230, 210, 60), Outline = Color.FromArgb(90, 160, 110), Other = Color.FromArgb(90, 90, 120);
    object? content;

    public DrawingView() { DoubleBuffered = true; ResizeRedraw = true; }

    public void Show(object? value)
    {
        if (!ReferenceEquals(content, value)) (content as Image)?.Dispose();
        content = value;
        Invalidate();
    }

    protected override void Dispose(bool disposing) { if (disposing) (content as Image)?.Dispose(); base.Dispose(disposing); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.Clear(content is Footprint ? Color.Black : Color.White);
        switch (content)
        {
            case Image i:
                var k = Math.Min(1f, Math.Min((Width - 8f) / i.Width, (Height - 8f) / i.Height));
                g.DrawImage(i, (Width - i.Width * k) / 2, (Height - i.Height * k) / 2, i.Width * k, i.Height * k);
                break;
            case Symbol s: Draw(g, s); break;
            case Footprint f: Draw(g, f); break;
            case string text:
                TextRenderer.DrawText(g, text, Font, Rectangle.Inflate(ClientRectangle, -8, -8), SystemColors.GrayText, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak);
                break;
        }
        ControlPaint.DrawBorder(g, ClientRectangle, SystemColors.ControlDark, ButtonBorderStyle.Solid);
    }

    /// <summary>Scales the drawing to the control, with Y pointing up as in Altium.</summary>
    Func<double, double, PointF> Fit(IEnumerable<(double X, double Y)> points, out float scale)
    {
        var all = points.DefaultIfEmpty((0, 0)).ToList();
        double left = all.Min(p => p.X), right = all.Max(p => p.X), bottom = all.Min(p => p.Y), top = all.Max(p => p.Y);
        var k = Math.Min((Width - 24) / Math.Max(right - left, 1e-6), (Height - 24) / Math.Max(top - bottom, 1e-6));
        scale = (float)Math.Max(k, 1e-6);
        return (x, y) => new((float)(Width / 2.0 + (x - (left + right) / 2) * k), (float)(Height / 2.0 - (y - (bottom + top) / 2) * k));
    }

    static void DrawArc(Graphics g, Pen pen, PointF centre, float radius, double start, double end)
    {
        if (radius < 0.1f) return;
        var sweep = end - start;
        while (sweep <= 0) sweep += 360;
        g.DrawArc(pen, centre.X - radius, centre.Y - radius, 2 * radius, 2 * radius, (float)-start, (float)-sweep);
    }

    static Color FromAltium(int c) => Color.FromArgb(c & 255, c >> 8 & 255, c >> 16 & 255);

    void Draw(Graphics g, Symbol s)
    {
        static (double X, double Y) End(SymbolPin p) => (p.X + p.Length * Math.Round(Math.Cos(p.Rotation * Math.PI / 180)), p.Y + p.Length * Math.Round(Math.Sin(p.Rotation * Math.PI / 180)));
        var at = Fit(s.Pins.SelectMany(p => new[] { (p.X, p.Y), End(p) })
            .Concat(s.Rectangles.SelectMany(r => new[] { (r.X1, r.Y1), (r.X2, r.Y2) }))
            .Concat(s.Polygons.SelectMany(p => p.Points))
            .Concat(s.Lines.SelectMany(l => new[] { (l.X1, l.Y1), (l.X2, l.Y2) }))
            .Concat(s.Arcs.SelectMany(a => new[] { (a.X - a.Radius, a.Y - a.Radius), (a.X + a.Radius, a.Y + a.Radius) })), out var k);
        foreach (var r in s.Rectangles)
        {
            PointF a = at(Math.Min(r.X1, r.X2), Math.Max(r.Y1, r.Y2)), b = at(Math.Max(r.X1, r.X2), Math.Min(r.Y1, r.Y2));
            using var fill = new SolidBrush(FromAltium(r.Fill)); using var pen = new Pen(FromAltium(r.Color));
            g.FillRectangle(fill, a.X, a.Y, b.X - a.X, b.Y - a.Y); g.DrawRectangle(pen, a.X, a.Y, b.X - a.X, b.Y - a.Y);
        }
        foreach (var p in s.Polygons)
        {
            using var fill = new SolidBrush(FromAltium(p.Fill)); using var pen = new Pen(FromAltium(p.Color));
            var corners = p.Points.Select(c => at(c.X, c.Y)).ToArray();
            g.FillPolygon(fill, corners); g.DrawPolygon(pen, corners);
        }
        foreach (var l in s.Lines) { using var pen = new Pen(FromAltium(l.Color)); g.DrawLine(pen, at(l.X1, l.Y1), at(l.X2, l.Y2)); }
        foreach (var a in s.Arcs) { using var pen = new Pen(FromAltium(a.Color)); DrawArc(g, pen, at(a.X, a.Y), (float)a.Radius * k, a.Start, a.End); }
        var size = Math.Min(70 * k, 14);
        using var font = size >= 4 ? new Font(Font.FontFamily, size, GraphicsUnit.Pixel) : null;
        foreach (var p in s.Pins)
        {
            var e = End(p); var (from, to) = (at(p.X, p.Y), at(e.X, e.Y));
            g.DrawLine(Pens.Black, from, to);
            if (font == null) continue;
            // Written as if the pin pointed right, then turned; text on left and bottom pins stays readable.
            var state = g.Save();
            g.TranslateTransform(from.X, from.Y);
            var turn = p.Rotation % 360; var flip = turn is 180 or 270;
            g.RotateTransform(-(flip ? turn - 180 : turn));
            var sign = flip ? -1 : 1; var length = (float)p.Length * k;
            if (p.ShowName) { var w = g.MeasureString(p.Name, font).Width; g.DrawString(p.Name, font, Brushes.Black, sign > 0 ? -w - 2 : 2, -font.Height / 2f); }
            var n = g.MeasureString(p.Designator, font).Width;
            g.DrawString(p.Designator, font, Brushes.DimGray, sign * length / 2 - n / 2, -font.Height);
            g.Restore(state);
        }
    }

    void Draw(Graphics g, Footprint f)
    {
        var at = Fit(f.Pads.SelectMany(p => { var r = Math.Max(p.Width, p.Height) / 2; return new[] { (p.X - r, p.Y - r), (p.X + r, p.Y + r) }; })
            .Concat(f.Regions.SelectMany(r => r.Points))
            .Concat(f.Tracks.SelectMany(t => new[] { (t.X1, t.Y1), (t.X2, t.Y2) }))
            .Concat(f.Arcs.SelectMany(a => new[] { (a.X - a.Radius, a.Y - a.Radius), (a.X + a.Radius, a.Y + a.Radius) })), out var k);
        Pen Line(PcbLayer layer, double width) => new(layer switch { PcbLayer.TopOverlay => Silk, PcbLayer.TopCopper => Copper, PcbLayer.Assembly => Outline, _ => Other }, Math.Max(1, (float)width * k)) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        foreach (var r in f.Regions.Where(r => r.Layer is PcbLayer.TopCopper or PcbLayer.TopOverlay))
        {
            using var fill = new SolidBrush(r.Layer == PcbLayer.TopCopper ? Copper : Silk);
            g.FillPolygon(fill, r.Points.Select(p => at(p.X, p.Y)).ToArray());
        }
        foreach (var p in f.Pads)
        {
            var c = at(p.X, p.Y); float w = (float)p.Width * k, h = (float)p.Height * k;
            var state = g.Save();
            g.TranslateTransform(c.X, c.Y); g.RotateTransform((float)-p.Rotation);
            using var brush = new SolidBrush(p.Hole > 0 ? Through : Copper);
            if (p.Round && Math.Min(w, h) > 1)
            {
                using var path = new GraphicsPath(); var d = Math.Min(w, h);
                path.AddArc(-w / 2, -h / 2, d, d, 180, 90); path.AddArc(w / 2 - d, -h / 2, d, d, 270, 90);
                path.AddArc(w / 2 - d, h / 2 - d, d, d, 0, 90); path.AddArc(-w / 2, h / 2 - d, d, d, 90, 90);
                path.CloseFigure(); g.FillPath(brush, path);
            }
            else g.FillRectangle(brush, -w / 2, -h / 2, w, h);
            var hole = (float)p.Hole * k;
            if (hole > 0)
            {
                var slot = Math.Max(0, (float)(p.Slot - p.Hole) * k / 2);
                g.RotateTransform((float)-p.SlotRotation);
                using var drill = new Pen(Color.Black, hole) { StartCap = LineCap.Round, EndCap = LineCap.Round };
                if (slot > 0) g.DrawLine(drill, -slot, 0, slot, 0); else g.FillEllipse(Brushes.Black, -hole / 2, -hole / 2, hole, hole);
            }
            g.Restore(state);
            var size = Math.Min(Math.Min(w, h) * 0.7f, 14);
            if (size < 6) continue;
            using var font = new Font(Font.FontFamily, size, GraphicsUnit.Pixel);
            var text = g.MeasureString(p.Name, font);
            if (text.Width < Math.Max(w, h) + 4) g.DrawString(p.Name, font, Brushes.White, c.X - text.Width / 2, c.Y - text.Height / 2);
        }
        foreach (var t in f.Tracks) { using var pen = Line(t.Layer, t.Width); g.DrawLine(pen, at(t.X1, t.Y1), at(t.X2, t.Y2)); }
        foreach (var a in f.Arcs) { using var pen = Line(a.Layer, a.Width); DrawArc(g, pen, at(a.X, a.Y), (float)a.Radius * k, a.Start, a.End); }
    }
}

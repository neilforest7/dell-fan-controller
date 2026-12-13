using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Linq;
using System.Windows.Forms;

namespace DellFanControl;

internal static class Theme
{
    public static readonly Color Bg = Color.FromArgb(12, 17, 23);
    public static readonly Color Surface = Color.FromArgb(21, 29, 38);
    public static readonly Color SurfaceAlt = Color.FromArgb(32, 43, 55);
    public static readonly Color SurfaceHover = Color.FromArgb(42, 57, 72);
    public static readonly Color Border = Color.FromArgb(41, 54, 66);
    public static readonly Color BorderStrong = Color.FromArgb(66, 84, 99);
    public static readonly Color Text = Color.FromArgb(240, 245, 250);
    public static readonly Color TextDim = Color.FromArgb(177, 191, 206);
    public static readonly Color TextFaint = Color.FromArgb(142, 159, 178);
    public static readonly Color Accent = Color.FromArgb(84, 225, 193);
    public static readonly Color AccentDeep = Color.FromArgb(35, 141, 127);
    public static readonly Color AccentSoft = Color.FromArgb(25, 63, 64);
    public static readonly Color Good = Color.FromArgb(97, 221, 165);
    public static readonly Color Warn = Color.FromArgb(255, 189, 102);
    public static readonly Color Danger = Color.FromArgb(255, 128, 136);

    public static readonly FontFamily Ui;
    public static readonly FontFamily Mono;

    static Theme()
    {
        Ui = Pick("Microsoft YaHei UI", "Microsoft YaHei", "Segoe UI", "Arial");
        Mono = Pick("Cascadia Mono", "Consolas", "Courier New");
    }

    private static FontFamily Pick(params string[] names)
    {
        var installed = FontFamily.Families.Select(f => f.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var n in names)
            if (installed.Contains(n)) return new FontFamily(n);
        return FontFamily.GenericSansSerif;
    }

    public static Font F(float size, FontStyle style = FontStyle.Regular)
        => new(Ui, size, style, GraphicsUnit.Point);

    public static Font M(float size, FontStyle style = FontStyle.Regular)
        => new(Mono, size, style, GraphicsUnit.Point);

    public static GraphicsPath RoundRect(Rectangle r, int radius)
    {
        var path = new GraphicsPath();
        int d = Math.Max(1, Math.Min(radius * 2, Math.Min(r.Width, r.Height)));
        if (d <= 2) { path.AddRectangle(r); return path; }

        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    public static void FillRound(Graphics g, Rectangle r, int radius, Color color)
    {
        using var path = RoundRect(r, radius);
        using var brush = new SolidBrush(color);
        g.FillPath(brush, path);
    }

    public static void DrawRound(Graphics g, Rectangle r, int radius, Color color, float width = 1f)
    {
        using var path = RoundRect(r, radius);
        using var pen = new Pen(color, width);
        g.DrawPath(pen, path);
    }

    public static void DrawText(Graphics g, string text, Font font, Color color, Rectangle bounds,
        TextFormatFlags flags = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding)
    {
        TextRenderer.DrawText(g, text, font, bounds, color, flags);
    }

    public static Color StatusColor(string status)
    {
        if (string.IsNullOrWhiteSpace(status)) return TextDim;
        switch (status.Trim().ToLowerInvariant())
        {
            case "ok": return Good;
            case "nc": case "non-critical": case "warn": return Warn;
            case "cr": case "critical": case "nr": case "lnr": case "unc": return Danger;
            default: return TextDim;
        }
    }

    public static Color TempColor(double? t)
    {
        if (!t.HasValue) return TextDim;
        if (t.Value >= 80) return Danger;
        if (t.Value >= 65) return Warn;
        return Good;
    }
}

using System.Drawing.Drawing2D;

namespace DellFanControl.UI;

internal sealed class Rotor : Control
{
    internal Rotor()
    {
        DoubleBuffered = true;
        ResizeRedraw = true;
        TabStop = false;
        AccessibleRole = AccessibleRole.Graphic;
        AccessibleName = "风扇";
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var scale = Math.Min(Width, Height) / 100f;
        g.TranslateTransform(Width / 2f, Height / 2f);
        g.ScaleTransform(scale, scale);
        using var ink = new SolidBrush(ForeColor);
        using var outline = new Pen(Color.FromArgb(130, ForeColor), 2.5f);
        g.DrawEllipse(outline, -48, -48, 96, 96);
        using var blade = new GraphicsPath();
        blade.AddBezier(-4, -13, -9, -36, 10, -46, 21, -34);
        blade.AddBezier(21, -34, 27, -23, 12, -25, 6, -11);
        blade.CloseFigure();
        for (int i = 0; i < 7; i++)
        {
            g.FillPath(ink, blade);
            g.RotateTransform(360f / 7);
        }
        g.FillEllipse(ink, -9, -9, 18, 18);
    }
}

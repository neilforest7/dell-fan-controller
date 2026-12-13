using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace DellFanControl.UI;

internal static class Dpi
{
    public static int Px(Control c, int value) => (int)Math.Round(value * c.DeviceDpi / 96.0);
    public static float Px(Control c, float value) => (float)(value * c.DeviceDpi / 96.0);
}

/// <summary>Rounded surface with an optional drawn title.</summary>
public class Card : Panel
{
    private string _title;
    private string _hint;

    public Card()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        BackColor = Theme.Surface;
        Padding = new Padding(Dpi.Px(this, 16), Dpi.Px(this, 10), Dpi.Px(this, 16), Dpi.Px(this, 10));
        TitleFont = Theme.F(10.5f, FontStyle.Bold);
    }

    public string Title
    {
        get => _title;
        set { _title = value; Invalidate(); }
    }

    /// <summary>Right aligned secondary text on the title row.</summary>
    public string Hint
    {
        get => _hint;
        set { _hint = value; Invalidate(); }
    }

    public Font TitleFont { get; set; }

    public int Radius { get; set; } = 12;

    /// <summary>Y offset where content may start (below the title row).</summary>
    public int ContentTop => string.IsNullOrEmpty(_title)
        ? Padding.Top
        : Padding.Top + Dpi.Px(this, 34);

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Parent?.BackColor ?? Theme.Bg);
        var r = new Rectangle(0, 0, Width - 1, Height - 1);

        using (var path = Theme.RoundRect(r, Dpi.Px(this, Radius)))
        using (var brush = new SolidBrush(Theme.Surface))
        {
            g.FillPath(brush, path);
            using var pen = new Pen(Theme.Border, 1f);
            g.DrawPath(pen, path);
        }

        if (!string.IsNullOrEmpty(_title))
        {
            var area = new Rectangle(Padding.Left, Padding.Top, Width - Padding.Horizontal, Dpi.Px(this, 22));
            var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding |
                        TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
            Theme.DrawText(g, _title, TitleFont, Theme.Text, area, flags);
            if (!string.IsNullOrEmpty(_hint))
            {
                using var hintFont = Theme.F(8.75f);
                int titleWidth = TextRenderer.MeasureText(g, _title, TitleFont, Size.Empty, flags).Width + Dpi.Px(this, 12);
                if (area.Width > titleWidth)
                    Theme.DrawText(g, _hint, hintFont, Theme.TextDim,
                        new Rectangle(area.Left + titleWidth, area.Top, area.Width - titleWidth, area.Height),
                        flags | TextFormatFlags.Right);
            }
        }

        base.OnPaint(e);
    }
}

public enum ButtonVariant { Primary, Ghost, Danger, Subtle, Selected }

public class AccentButton : Button
{
    private bool _hover;
    private bool _pressed;

    public AccentButton()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        Cursor = Cursors.Hand;
        Font = Theme.F(9f, FontStyle.Bold);
        Height = 34;
        UseVisualStyleBackColor = false;
        BackColor = Theme.Surface;
        ForeColor = Theme.Text;
    }

    public ButtonVariant Variant { get; set; } = ButtonVariant.Primary;
    public int Radius { get; set; } = 8;
    public Color Tint { get; set; } = Color.Empty;

    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; _pressed = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { _pressed = true; Invalidate(); base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { _pressed = false; Invalidate(); base.OnMouseUp(e); }
    protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }

    protected override void OnPaint(PaintEventArgs pevent)
    {
        var g = pevent.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(BackColor);

        var r = new Rectangle(0, 0, Width - 1, Height - 1);
        Color fill, text, border = Color.Empty;
        Color tint = Tint.IsEmpty ? Theme.Accent : Tint;

        switch (Variant)
        {
            case ButtonVariant.Primary:
                fill = _pressed ? ControlPaint.Dark(tint, 0.08f) : (_hover ? ControlPaint.Light(tint, 0.17f) : tint);
                text = Theme.Bg;
                break;
            case ButtonVariant.Selected:
                fill = Theme.AccentSoft;
                text = border = Theme.Accent;
                break;
            case ButtonVariant.Danger:
                fill = _pressed ? ControlPaint.Dark(Theme.Danger, 0.15f) : (_hover ? ControlPaint.Light(Theme.Danger, 0.1f) : Theme.Danger);
                text = Theme.Bg;
                break;
            case ButtonVariant.Subtle:
                fill = _pressed ? Theme.AccentSoft : _hover ? Theme.SurfaceHover : Theme.SurfaceAlt;
                text = _hover ? Theme.Accent : Theme.Text;
                border = _hover ? Theme.Accent : Theme.Border;
                break;
            default: // Ghost
                fill = _pressed ? Theme.AccentSoft : _hover ? Theme.SurfaceHover : Theme.Surface;
                text = _hover ? Theme.Accent : Theme.Text;
                border = _hover ? Theme.Accent : Theme.BorderStrong;
                break;
        }

        if (!Enabled)
        {
            fill = Theme.SurfaceAlt;
            text = Theme.TextFaint;
            border = Theme.Border;
        }

        using (var path = Theme.RoundRect(r, Dpi.Px(this, Radius)))
        using (var brush = new SolidBrush(fill))
        {
            g.FillPath(brush, path);
            if (!border.IsEmpty)
            {
                using var pen = new Pen(border, 1f);
                g.DrawPath(pen, path);
            }
        }

        var flags = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                    TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix |
                    TextFormatFlags.SingleLine;
        int pad = Dpi.Px(this, 6);
        Theme.DrawText(g, Text, Font, text, new Rectangle(pad, 0, Math.Max(0, Width - pad * 2), Height), flags);
        if (Focused && ShowFocusCues)
        {
            r.Inflate(-Dpi.Px(this, 3), -Dpi.Px(this, 3));
            Theme.DrawRound(g, r, Dpi.Px(this, Radius - 2), Variant == ButtonVariant.Primary ? Theme.Bg : Theme.Accent);
        }
    }
}

/// <summary>Native-feeling slider used for fan percentages (TrackBar cannot be themed).</summary>
public class FanSlider : Control
{
    private int _value;
    private bool _dragging;
    private int _dragOffset;

    public FanSlider()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        Height = 30;
        AccessibleRole = AccessibleRole.Slider;
        TabStop = true;
        Font = Theme.F(9f, FontStyle.Bold);
    }

    public int Minimum { get; set; }
    public int Maximum { get; set; } = 100;
    public Color Tint { get; set; } = Theme.Accent;
    public bool ShowValue { get; set; } = true;

    public int Value
    {
        get => _value;
        set
        {
            int v = Math.Clamp(value, Minimum, Maximum);
            if (v == _value) return;
            _value = v;
            Invalidate();
            ValueChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public event EventHandler ValueChanged;

    private Rectangle TrackRect
    {
        get
        {
            int inset = Dpi.Px(this, 10);
            int right = Width - (ShowValue ? Dpi.Px(this, 52) : 0);
            int thickness = Dpi.Px(this, 5);
            return new Rectangle(inset, (Height - thickness) / 2, Math.Max(1, right - inset * 2), thickness);
        }
    }

    private int ThumbX => TrackRect.Left + (int)Math.Round(TrackRect.Width *
        ((double)_value - Minimum) / Math.Max(1, Maximum - Minimum));

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Parent?.BackColor ?? Theme.Surface);

        var track = TrackRect;
        var color = Enabled ? Tint : Theme.TextFaint;
        Theme.FillRound(g, track, track.Height / 2, Theme.BorderStrong);
        int cx = ThumbX;
        if (cx > track.Left)
            Theme.FillRound(g, new Rectangle(track.Left, track.Top, Math.Max(track.Height, cx - track.Left), track.Height),
                track.Height / 2, color);

        int radius = Dpi.Px(this, _dragging ? 8 : 7);
        var knob = new Rectangle(cx - radius, Height / 2 - radius, radius * 2, radius * 2);
        using (var brush = new SolidBrush(color))
            g.FillEllipse(brush, knob);
        if (Focused)
        {
            knob.Inflate(Dpi.Px(this, 2), Dpi.Px(this, 2));
            using var pen = new Pen(Theme.Text, Dpi.Px(this, 1f));
            g.DrawEllipse(pen, knob);
        }
        if (ShowValue)
            Theme.DrawText(g, _value + "%", Font, color,
                new Rectangle(Width - Dpi.Px(this, 48), 0, Dpi.Px(this, 48), Height),
                TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
    }

    private void SetFromX(int x)
    {
        var track = TrackRect;
        double ratio = (double)(x - track.X) / Math.Max(1, track.Width);
        Value = (int)Math.Round(Minimum + ratio * (Maximum - Minimum));
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        if (ShowValue && e.X >= Width - Dpi.Px(this, 52)) return;
        Focus();
        int offset = e.X - ThumbX;
        _dragOffset = Math.Abs(offset) <= Dpi.Px(this, 7) ? offset : 0;
        _dragging = true;
        Capture = true;
        if (_dragOffset == 0) SetFromX(e.X);
        Invalidate();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_dragging) SetFromX(e.X - _dragOffset);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button == MouseButtons.Left) Capture = false;
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        base.OnMouseCaptureChanged(e);
        if (!Capture) { _dragging = false; Invalidate(); }
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        if (!Focused) { base.OnMouseWheel(e); return; }
        Value += Math.Sign(e.Delta);
        if (e is HandledMouseEventArgs handled) handled.Handled = true;
    }

    protected override bool IsInputKey(Keys keyData) => (keyData & Keys.KeyCode) switch
    {
        Keys.Left or Keys.Right or Keys.Up or Keys.Down or Keys.Home or Keys.End or Keys.PageUp or Keys.PageDown => true,
        _ => base.IsInputKey(keyData)
    };

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        switch (e.KeyCode)
        {
            case Keys.Left: case Keys.Down: Value -= e.Shift ? 5 : 1; break;
            case Keys.Right: case Keys.Up: Value += e.Shift ? 5 : 1; break;
            case Keys.PageDown: Value -= 10; break;
            case Keys.PageUp: Value += 10; break;
            case Keys.Home: Value = Minimum; break;
            case Keys.End: Value = Maximum; break;
            default: return;
        }
        e.SuppressKeyPress = true;
    }

    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
}

public class ToggleSwitch : Control
{
    private bool _checked;
    private bool _hover;

    public ToggleSwitch()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        AccessibleRole = AccessibleRole.CheckButton;
        Size = new Size(Dpi.Px(this, 46), Dpi.Px(this, 24));
        Cursor = Cursors.Hand;
        TabStop = true;
    }

    public bool Checked
    {
        get => _checked;
        set
        {
            if (_checked == value) return;
            _checked = value;
            Invalidate();
            CheckedChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public event EventHandler CheckedChanged;

    protected override void OnClick(EventArgs e)
    {
        base.OnClick(e);
        Checked = !Checked;
    }

    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Parent?.BackColor ?? Theme.Surface);

        var r = new Rectangle(0, 0, Width - 1, Height - 1);
        Color track = _checked ? Theme.Accent : (_hover ? Theme.SurfaceHover : Theme.SurfaceAlt);
        if (!Enabled) track = Theme.SurfaceAlt;
        Theme.FillRound(g, r, Height / 2, track);
        Theme.DrawRound(g, r, Height / 2, Focused ? Theme.Text : _checked && Enabled ? Theme.Accent : Theme.BorderStrong,
            Dpi.Px(this, Focused ? 2f : 1f));

        int d = Height - Dpi.Px(this, 6);
        int x = _checked ? Width - d - Dpi.Px(this, 3) : Dpi.Px(this, 3);
        var knob = new Rectangle(x, Dpi.Px(this, 3), d, d);
        using var brush = new SolidBrush(!Enabled ? Theme.TextFaint : _checked ? Theme.Bg : Theme.TextDim);
        g.FillEllipse(brush, knob);
    }

    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Space) e.Handled = true;
        base.OnKeyDown(e);
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Space && Focused) { OnClick(EventArgs.Empty); e.Handled = true; }
        base.OnKeyUp(e);
    }
}

public class SegmentedTabs : Control
{
    private int _selected;
    private int _hover = -1;

    public SegmentedTabs()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        SetStyle(ControlStyles.Selectable, true);
        AccessibleRole = AccessibleRole.PageTabList;
        TabStop = true;
        Height = 38;
        Cursor = Cursors.Hand;
        Font = Theme.F(9f, FontStyle.Bold);
    }

    public List<string> Items { get; } = new();

    public int SelectedIndex
    {
        get => _selected;
        set
        {
            int v = Math.Clamp(value, 0, Math.Max(0, Items.Count - 1));
            if (v == _selected) return;
            _selected = v;
            Invalidate();
            SelectionChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public event EventHandler SelectionChanged;

    public void SetItems(params string[] items)
    {
        Items.Clear();
        Items.AddRange(items);
        _selected = Math.Clamp(_selected, 0, Math.Max(0, Items.Count - 1));
        Invalidate();
    }

    private Rectangle ItemRect(int i)
    {
        int pad = Dpi.Px(this, 4);
        int w = Width - pad * 2;
        int start = pad + i * w / Items.Count;
        int end = pad + (i + 1) * w / Items.Count;
        return new Rectangle(start, pad, end - start, Height - pad * 2);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Parent?.BackColor ?? Theme.Bg);

        Theme.FillRound(g, new Rectangle(0, 0, Width - 1, Height - 1), Dpi.Px(this, 9), Theme.Surface);
        Theme.DrawRound(g, new Rectangle(0, 0, Width - 1, Height - 1), Dpi.Px(this, 9), Theme.Border);

        for (int i = 0; i < Items.Count; i++)
        {
            var r = ItemRect(i);
            bool active = i == _selected;
            int radius = Dpi.Px(this, 6);
            if (active) Theme.FillRound(g, r, radius, Enabled ? Theme.AccentSoft : Theme.SurfaceAlt);
            else if (i == _hover) Theme.FillRound(g, r, radius, Theme.SurfaceHover);
            if (active && Focused && ShowFocusCues) Theme.DrawRound(g, r, radius, Theme.Accent);

            var color = !Enabled ? Theme.TextFaint : active ? Theme.Accent : i == _hover ? Theme.Text : Theme.TextDim;
            Theme.DrawText(g, Items[i], Font, color, r,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
        }
    }

    private int HitTest(Point pt)
    {
        for (int i = 0; i < Items.Count; i++)
            if (ItemRect(i).Contains(pt)) return i;
        return -1;
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        int index = HitTest(e.Location);
        if (index >= 0) { Focus(); SelectedIndex = index; }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        int index = HitTest(e.Location);
        if (_hover == index) return;
        _hover = index;
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover = -1; Invalidate(); }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    protected override bool IsInputKey(Keys keyData) =>
        keyData is Keys.Left or Keys.Right or Keys.Home or Keys.End || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        switch (e.KeyCode)
        {
            case Keys.Left: SelectedIndex--; break;
            case Keys.Right: SelectedIndex++; break;
            case Keys.Home: SelectedIndex = 0; break;
            case Keys.End: SelectedIndex = Items.Count - 1; break;
            default: return;
        }
        e.SuppressKeyPress = true;
    }
}

/// <summary>TextBox with a rounded, focus-aware frame.</summary>
public class TextInput : Panel
{
    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "SendMessageW")]
    private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, string lParam);

    private const int EM_SETCUEBANNER = 0x1501;
    private bool _focused;

    public readonly TextBox Box = new();

    public TextInput()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        BackColor = Theme.Surface;
        Height = 36;
        Padding = new Padding(Dpi.Px(this, 11), 0, Dpi.Px(this, 11), 0);

        Box.BorderStyle = BorderStyle.None;
        Box.BackColor = Theme.SurfaceAlt;
        Box.ForeColor = Theme.Text;
        Box.Font = Theme.F(9.75f);
        Box.GotFocus += (s, e) => { _focused = true; Invalidate(); };
        Box.LostFocus += (s, e) => { _focused = false; Invalidate(); };
        Box.HandleCreated += (s, e) => ApplyCue();
        Controls.Add(Box);
    }

    public string Placeholder { get; set; }

    public override string Text
    {
        get => Box.Text;
        set => Box.Text = value;
    }

    public bool ReadOnlyField
    {
        get => Box.ReadOnly;
        set { Box.ReadOnly = value; Box.BackColor = Theme.Surface; }
    }

    public char PasswordChar
    {
        get => Box.PasswordChar;
        set => Box.PasswordChar = value;
    }

    public new event EventHandler TextChanged
    {
        add => Box.TextChanged += value;
        remove => Box.TextChanged -= value;
    }

    private void ApplyCue()
    {
        if (!string.IsNullOrEmpty(Placeholder))
            SendMessage(Box.Handle, EM_SETCUEBANNER, (IntPtr)1, Placeholder);
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        int h = Box.PreferredHeight;
        Box.SetBounds(Padding.Left, (Height - h) / 2, Math.Max(1, Width - Padding.Horizontal), h);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(BackColor);

        var r = new Rectangle(0, 0, Width - 1, Height - 1);
        Theme.FillRound(g, r, Dpi.Px(this, 8), Theme.SurfaceAlt);
        Theme.DrawRound(g, r, Dpi.Px(this, 8), _focused ? Theme.Accent : Theme.BorderStrong);
    }
}

public class StatusPill : Control
{
    private Color _dot = Theme.TextFaint;

    public StatusPill()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        TabStop = false;
        Text = "未连接";
        Height = 26;
        Font = Theme.F(8.75f, FontStyle.Bold);
        BackColor = Theme.Bg;
    }

    public void Set(string text, Color dot)
    {
        Text = text;
        _dot = dot;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(BackColor);

        var r = new Rectangle(0, 0, Width - 1, Height - 1);
        Theme.FillRound(g, r, Height / 2, Theme.SurfaceAlt);
        Theme.DrawRound(g, r, Height / 2, Theme.Border);

        int d = Dpi.Px(this, 7);
        using (var dotBrush = new SolidBrush(_dot))
            g.FillEllipse(dotBrush, new Rectangle(Dpi.Px(this, 9), (Height - d) / 2, d, d));

        Theme.DrawText(g, Text, Font, Theme.Text,
            new Rectangle(Dpi.Px(this, 21), 0, Width - Dpi.Px(this, 27), Height),
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding |
            TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
    }
}

/// <summary>
/// Dark replacement for NumericUpDown: WinForms' native spinner ignores BackColor
/// once visual styles are on, which looks broken inside a dark card.
/// </summary>
public class DarkNumber : Panel
{
    private readonly TextBox _box = new();
    private int _value;

    public DarkNumber()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        BackColor = Theme.Surface;
        Height = 30;
        Padding = new Padding(Dpi.Px(this, 8), 0, Dpi.Px(this, 24), 0);

        _box.BorderStyle = BorderStyle.None;
        _box.BackColor = Theme.SurfaceAlt;
        _box.ForeColor = Theme.Text;
        _box.Font = Theme.F(9.5f);
        _box.TextAlign = HorizontalAlignment.Right;
        _box.KeyPress += (_, e) => e.Handled = !char.IsControl(e.KeyChar) && !char.IsAsciiDigit(e.KeyChar);
        _box.KeyDown += (_, e) =>
        {
            switch (e.KeyCode)
            {
                case Keys.Up: Value += Increment; break;
                case Keys.Down: Value -= Increment; break;
                case Keys.Enter: Commit(); break;
                default: return;
            }
            _box.SelectAll();
            e.SuppressKeyPress = true;
        };
        _box.TextChanged += (_, _) =>
        {
            if (!int.TryParse(_box.Text, out int v) || v < Minimum || v > Maximum || v == _value) return;
            _value = v;
            ValueChanged?.Invoke(this, EventArgs.Empty);
        };
        _box.LostFocus += (_, _) => { Commit(); Invalidate(); };
        _box.GotFocus += (_, _) => { _box.SelectAll(); Invalidate(); };
        Controls.Add(_box);
    }

    private void Commit()
    {
        Value = int.TryParse(_box.Text, out int v) ? v : _value;
    }

    public int Minimum { get; set; }
    public int Maximum { get; set; } = 100;
    public int Increment { get; set; } = 1;
    public float TextSize
    {
        set
        {
            _box.Font = Theme.F(value, FontStyle.Bold);
            _box.ForeColor = Theme.Accent;
            Arrange();
        }
    }

    private string _suffix = "";
    public string Suffix
    {
        get => _suffix;
        set { _suffix = value ?? ""; Arrange(); Invalidate(); }
    }

    public int Value
    {
        get => _value;
        set
        {
            int v = Math.Clamp(value, Minimum, Maximum);
            bool changed = v != _value;
            _value = v;
            _box.Text = v.ToString();
            if (changed) ValueChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public event EventHandler ValueChanged;

    private int SuffixWidth => _suffix.Length == 0 ? 0 : Dpi.Px(this, 22);

    private void Arrange()
    {
        int h = _box.PreferredHeight;
        _box.SetBounds(Padding.Left, (Height - h) / 2, Math.Max(1, Width - Padding.Horizontal - SuffixWidth), h);
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        Arrange();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(BackColor);

        var r = new Rectangle(0, 0, Width - 1, Height - 1);
        Theme.FillRound(g, r, Dpi.Px(this, 7), Theme.SurfaceAlt);
        Theme.DrawRound(g, r, Dpi.Px(this, 7), _box.Focused ? Theme.Accent : Theme.BorderStrong);
        if (_suffix.Length > 0)
            Theme.DrawText(g, _suffix, Font, _box.ForeColor, new Rectangle(_box.Right, 0, SuffixWidth, Height),
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);

        int cx = Width - Dpi.Px(this, 12);
        int half = Height / 2;
        int offset = Math.Min(Dpi.Px(this, 9), Height / 4);
        int s = Dpi.Px(this, 3);
        using var pen = new Pen(Theme.TextDim, Dpi.Px(this, 1.5f)) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawLines(pen, new[]
        {
            new Point(cx - s, half - offset + s / 2),
            new Point(cx, half - offset - s / 2),
            new Point(cx + s, half - offset + s / 2)
        });
        g.DrawLines(pen, new[]
        {
            new Point(cx - s, half + offset - s / 2),
            new Point(cx, half + offset + s / 2),
            new Point(cx + s, half + offset - s / 2)
        });
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        _box.Focus();
        if (e.X >= Width - Padding.Right)
            Value += e.Y < Height / 2 ? Increment : -Increment;
        _box.SelectAll();
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        if (!_box.Focused) { base.OnMouseWheel(e); return; }
        Value += Math.Sign(e.Delta) * Increment;
        if (e is HandledMouseEventArgs handled) handled.Handled = true;
    }
}

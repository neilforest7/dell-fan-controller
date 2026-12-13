using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Globalization;
using System.Windows.Forms;
using DellFanControl.UI;

namespace DellFanControl;

public partial class MainForm
{
    private readonly SegmentedTabs _sensorFilter = new();
    private readonly Label _sensorCount = MakeLabel("", 10f, Theme.Text, FontStyle.Bold);
    private List<SensorReading> _readings = new();

    private void BuildSensorsPage()
    {
        var bar = new Panel { Dock = DockStyle.Top, Height = S(48), Padding = new Padding(S(4), 0, 0, S(10)) };
        _sensorFilter.AccessibleName = "传感器类型";
        _sensorFilter.SetItems("全部", "温度", "风扇", "电源", "其他");
        _sensorFilter.Dock = DockStyle.Right;
        _sensorFilter.Width = S(340);
        _sensorFilter.SelectionChanged += (_, _) => ShowReadings();
        _sensorCount.Dock = DockStyle.Fill;
        bar.Controls.Add(_sensorCount);
        bar.Controls.Add(_sensorFilter);

        _sensorGrid = MakeGrid();
        AddColumn("name", "传感器", 32, 116, DataGridViewContentAlignment.MiddleLeft);
        AddColumn("value", "读数", 14, 60, DataGridViewContentAlignment.MiddleRight);
        AddColumn("unit", "单位", 12, 54, DataGridViewContentAlignment.MiddleLeft);
        AddColumn("status", "状态", 14, 56, DataGridViewContentAlignment.MiddleCenter);
        AddColumn("lc", "临界下限", 14, 72, DataGridViewContentAlignment.MiddleRight);
        AddColumn("hc", "临界上限", 14, 72, DataGridViewContentAlignment.MiddleRight);

        void AddColumn(string name, string title, int weight, int minWidth, DataGridViewContentAlignment alignment)
        {
            var column = new DataGridViewTextBoxColumn
            {
                Name = name, HeaderText = title, FillWeight = weight, MinimumWidth = S(minWidth),
                SortMode = DataGridViewColumnSortMode.NotSortable
            };
            column.HeaderCell.Style.Alignment = column.DefaultCellStyle.Alignment = alignment;
            _sensorGrid.Columns.Add(column);
        }

        _sensorGrid.CellFormatting += FormatReading;
        _sensorGrid.Paint += (_, e) =>
        {
            if (_sensorGrid.RowCount != 0) return;
            var bounds = _sensorGrid.ClientRectangle;
            bounds.Y = _sensorGrid.ColumnHeadersHeight;
            bounds.Height -= bounds.Y;
            var message = _readings.Count == 0 ? "连接 iDRAC 后可查看传感器读数" : "未检测到此类传感器";
            Theme.DrawText(e.Graphics, message, _sensorGrid.Font, Theme.TextDim, bounds,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        };

        _pageSensors.Controls.Add(_sensorGrid);
        _pageSensors.Controls.Add(bar);
        ShowReadings();
    }

    private static int SensorCategory(SensorReading reading) =>
        reading.IsTemperature ? 1 : reading.IsFan ? 2 :
        reading.IsPower || reading.IsVoltage || reading.IsCurrent ? 3 : 4;

    private void UpdateSensorGrid(List<SensorReading> sensors)
    {
        int top = _sensorGrid.FirstDisplayedScrollingRowIndex;
        _readings = sensors.OrderBy(SensorCategory).ThenBy(s => s.Name).ToList();
        ShowReadings();
        if (top > 0 && top < _sensorGrid.RowCount && _sensorGrid.Visible)
            _sensorGrid.FirstDisplayedScrollingRowIndex = top;
    }

    private void ShowReadings()
    {
        var category = _sensorFilter.SelectedIndex;
        _sensorGrid.SuspendLayout();
        _sensorGrid.Rows.Clear();
        foreach (var s in _readings)
        {
            if (category != 0 && SensorCategory(s) != category) continue;
            int i = _sensorGrid.Rows.Add(s.Name, s.Display, s.Unit, s.Status, s.LowCritical, s.HighCritical);
            var row = _sensorGrid.Rows[i];
            row.Cells[1].Style.ForeColor = s.IsTemperature ? Theme.TempColor(s.Value)
                : s.IsFan ? Theme.Accent
                : s.IsPower ? Theme.Text
                : Theme.TextDim;
            row.Cells[3].Style.ForeColor = Theme.StatusColor(s.Status);
        }
        _sensorCount.Text = _readings.Count == 0 ? "传感器读数" : $"{_sensorGrid.RowCount} 项读数";
        _sensorGrid.ResumeLayout();
        _sensorGrid.Invalidate();
    }

    private static void FormatReading(object sender, DataGridViewCellFormattingEventArgs e)
    {
        if (e.ColumnIndex <= 0 || e.Value is not string raw) return;
        if (string.IsNullOrWhiteSpace(raw) || raw.Equals("na", StringComparison.OrdinalIgnoreCase))
        {
            e.Value = "—";
            e.CellStyle.ForeColor = Theme.TextFaint;
        }
        else if (e.ColumnIndex == 2)
        {
            e.Value = raw switch
            {
                "degrees C" => "°C", "Watts" => "W", "Volts" => "V", "Amps" => "A",
                "percent" => "%", "discrete" => "离散", _ => raw
            };
        }
        else if (e.ColumnIndex == 3)
        {
            e.Value = raw.ToLowerInvariant() switch
            {
                "ok" => "正常", "nc" => "警告", "cr" => "临界", "nr" => "严重", _ => raw
            };
        }
        else if (e.ColumnIndex >= 4 && decimal.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var limit))
        {
            e.Value = limit.ToString("G29", CultureInfo.InvariantCulture);
        }
    }

    private DataGridView MakeGrid()
    {
        var grid = new DataGridView
        {
            Dock = DockStyle.Fill,
            AccessibleName = "传感器读数和临界值",
            BackgroundColor = Theme.Surface,
            BorderStyle = BorderStyle.None,
            GridColor = Theme.Border,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            AllowUserToResizeRows = false,
            ReadOnly = true,
            RowHeadersVisible = false,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            MultiSelect = false,
            EnableHeadersVisualStyles = false,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
            ColumnHeadersHeight = S(38),
            ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None,
            ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing,
            Font = Theme.F(9.25f),
            CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal
        };
        grid.RowTemplate.Height = S(34);
        grid.ColumnHeadersDefaultCellStyle.BackColor = Theme.SurfaceAlt;
        grid.ColumnHeadersDefaultCellStyle.ForeColor = Theme.TextDim;
        grid.ColumnHeadersDefaultCellStyle.SelectionBackColor = Theme.SurfaceAlt;
        grid.ColumnHeadersDefaultCellStyle.SelectionForeColor = Theme.TextDim;
        grid.ColumnHeadersDefaultCellStyle.WrapMode = DataGridViewTriState.False;
        grid.ColumnHeadersDefaultCellStyle.Font = Theme.F(9f, FontStyle.Bold);
        grid.ColumnHeadersDefaultCellStyle.Padding = grid.DefaultCellStyle.Padding = new Padding(S(8), 0, S(8), 0);
        grid.DefaultCellStyle.BackColor = Theme.Surface;
        grid.DefaultCellStyle.ForeColor = Theme.Text;
        grid.DefaultCellStyle.SelectionBackColor = Theme.AccentSoft;
        grid.DefaultCellStyle.SelectionForeColor = Theme.Text;
        grid.HandleCreated += (_, _) => NativeDark.DarkenScrollbars(grid);
        return grid;
    }

    private DarkNumber MakeNum(int min, int max, int value) => new()
    {
        Minimum = min,
        Maximum = max,
        Value = value,
        Width = S(96),
        Height = S(34)
    };

    private void BindSettings()
    {
        _numPoll.Enabled = _tgAutoPoll.Checked;
        _numPoll.ValueChanged += (_, _) =>
        {
            _s.RefreshSeconds = _numPoll.Value;
            SaveSettings();
            ApplyPollInterval();
        };
        _numTimeout.ValueChanged += (_, _) =>
        {
            _s.TimeoutSeconds = _numTimeout.Value;
            SaveSettings();
        };
        _tgAutoPoll.CheckedChanged += (_, _) =>
        {
            _s.AutoPoll = _numPoll.Enabled = _tgAutoPoll.Checked;
            SaveSettings();
            ApplyPollInterval();
        };
        _tgSavePw.CheckedChanged += (_, _) =>
        {
            _s.SavePassword = _tgSavePw.Checked;
            PersistConnection();
        };
    }

    private void BuildSettingsPage()
    {
        var stack = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
        stack.HandleCreated += (_, _) => NativeDark.DarkenScrollbars(stack);
        _pageSettings.Controls.Add(stack);

        _numPoll = MakeNum(3, 300, 10);
        _numTimeout = MakeNum(5, 180, 25);
        _tgAutoPoll = new ToggleSwitch();
        _tgSavePw = new ToggleSwitch();
        _tips.SetToolTip(_tgSavePw, "使用 Windows DPAPI 为当前用户加密");
        _tips.SetToolTip(_numPoll, "3 至 300 秒");
        _tips.SetToolTip(_numTimeout, "5 至 180 秒");

        var about = new Card { Title = "关于", Dock = DockStyle.Top, Height = S(166) };
        _lblAbout = MakeLabel("", 9.5f, Theme.TextDim);
        _lblAbout.Dock = DockStyle.Fill;
        _lblAbout.TextAlign = ContentAlignment.TopLeft;
        about.Padding = new Padding(S(16), S(10), S(16), S(16));
        var actions = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = S(36), WrapContents = false };
        actions.Controls.Add(FolderButton("打开配置文件夹", System.IO.Path.GetDirectoryName(AppSettings.FilePath)));
        actions.Controls.Add(FolderButton("打开日志文件夹", Log.Dir));
        about.Controls.Add(_lblAbout);
        about.Controls.Add(actions);
        about.Controls.Add(new Panel { Dock = DockStyle.Top, Height = S(34), BackColor = Color.Transparent });
        stack.Controls.Add(about);

        void AddSection(string title, string label1, Control field1, string label2, Control field2)
        {
            var card = new Card { Title = title, Dock = DockStyle.Top, Height = S(150) };
            var rows = new TableLayoutPanel
            {
                Dock = DockStyle.Bottom, RowCount = 2, ColumnCount = 2, Height = S(98),
                Margin = Padding.Empty, BackColor = Theme.Surface
            };
            rows.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            rows.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, S(100)));
            void AddRow(int index, string text, Control field)
            {
                var label = MakeLabel(text, 9.5f, Theme.Text);
                label.Dock = DockStyle.Fill;
                label.Margin = Padding.Empty;
                field.Anchor = AnchorStyles.Right;
                field.Margin = Padding.Empty;
                field.AccessibleName = text;
                if (field is ToggleSwitch toggle)
                {
                    label.Cursor = Cursors.Hand;
                    label.Click += (_, _) => toggle.Checked = !toggle.Checked;
                }
                rows.RowStyles.Add(new RowStyle(SizeType.Percent, 50f));
                rows.Controls.Add(label, 0, index);
                rows.Controls.Add(field, 1, index);
            }
            AddRow(0, label1, field1);
            AddRow(1, label2, field2);
            card.Controls.Add(rows);
            stack.Controls.Add(new Panel { Dock = DockStyle.Top, Height = S(12) });
            stack.Controls.Add(card);
        }

        AddSection("iDRAC 连接", "命令超时（秒）", _numTimeout, "在此电脑上加密保存密码", _tgSavePw);
        AddSection("传感器", "窗口打开时自动刷新", _tgAutoPoll, "刷新间隔（秒）", _numPoll);
    }

    private AccentButton FolderButton(string text, string path)
    {
        var button = new AccentButton
        {
            Text = text, Variant = ButtonVariant.Subtle, Size = new Size(S(136), S(34)),
            Margin = new Padding(0, 0, S(8), 0)
        };
        button.Click += (_, _) => OpenFolder(path);
        _tips.SetToolTip(button, path);
        return button;
    }

    private void BuildLogPage()
    {
        var card = new Card { Dock = DockStyle.Fill };
        var bar = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.RightToLeft, WrapContents = false,
            Dock = DockStyle.Fill
        };
        var clear = new AccentButton { Text = "清空视图", Variant = ButtonVariant.Ghost, Size = new Size(S(92), S(34)) };
        var copy = new AccentButton { Text = "复制全部", Variant = ButtonVariant.Subtle, Size = new Size(S(92), S(34)) };
        var folder = FolderButton("打开日志文件夹", Log.Dir);
        clear.Margin = copy.Margin = folder.Margin = new Padding(S(8), 0, 0, 0);
        bar.Controls.AddRange(new Control[] { folder, copy, clear });
        var title = MakeLabel("本次运行", 10.5f, Theme.Text, FontStyle.Bold);
        title.Dock = DockStyle.Left;
        title.Width = S(96);
        var toolbar = new Panel { Dock = DockStyle.Top, Height = S(50), Padding = new Padding(0, S(4), 0, S(12)) };
        toolbar.Controls.Add(bar);
        toolbar.Controls.Add(title);
        _logBox = new RichTextBox
        {
            AccessibleName = "本次运行日志",
            Dock = DockStyle.Fill, BackColor = Theme.Surface, ForeColor = Theme.TextDim,
            BorderStyle = BorderStyle.None, Font = Theme.M(10f), ReadOnly = true,
            WordWrap = true, DetectUrls = false, ScrollBars = RichTextBoxScrollBars.Vertical
        };
        _logBox.HandleCreated += (_, _) => NativeDark.DarkenScrollbars(_logBox);
        clear.Click += (_, _) => _logBox.Clear();
        copy.Click += (_, _) =>
        {
            if (_logBox.TextLength == 0) return;
            try
            {
                Clipboard.SetText(_logBox.Text);
                SetStatus("已复制本次运行日志", Theme.Good);
            }
            catch (System.Runtime.InteropServices.ExternalException)
            {
                SetStatus("剪贴板被占用，请重试", Theme.Warn);
            }
        };
        _logBox.TextChanged += (_, _) => clear.Enabled = copy.Enabled = _logBox.TextLength != 0;
        card.Controls.Add(_logBox);
        card.Controls.Add(toolbar);
        _pageLog.Controls.Add(card);
    }
}

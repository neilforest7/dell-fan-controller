using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using DellFanControl.UI;

namespace DellFanControl;

public partial class MainForm
{
    // ================================================================ setup

    private void LoadSettingsIntoUi()
    {
        _host.Text = _s.Host;
        _user.Text = _s.User;
        _pw.Text = _s.Password;
        _iface.SelectedIndex = Math.Max(0, _iface.Items.FindIndex(i => i == _s.Interface));
        _sliderAll.Value = 30;
        _numAll.Value = 30;

        _tgAutoPoll.Checked = _s.AutoPoll;
        _tgSavePw.Checked = _s.SavePassword;

        _numPoll.Value = Math.Clamp(_s.RefreshSeconds, _numPoll.Minimum, _numPoll.Maximum);
        _numTimeout.Value = Math.Clamp(_s.TimeoutSeconds, _numTimeout.Minimum, _numTimeout.Maximum);
        RebuildPresetButtons();

        _host.TextChanged += (_, _) => { _pw.Text = ""; ResetConnection(); };
        _user.TextChanged += (_, _) => { _pw.Text = ""; ResetConnection(); };
        _pw.TextChanged += (_, _) => ResetConnection();
        _iface.SelectionChanged += (_, _) => ResetConnection();

        _lblAbout.Text = $"Dell 风扇控制器   v{Application.ProductVersion}\r\n内置 ipmitool 1.8.14.dell47";

        AppendLog($"Dell 风扇控制器 v{Application.ProductVersion} 启动", Theme.Text);
    }

    private void SyncConnection()
    {
        _ipmi.Connection = new IpmiConnection
        {
            Host = _host.Text.Trim(),
            User = _user.Text.Trim(),
            Password = _pw.Text,
            Interface = _iface.Items.Count > 0 ? _iface.Items[_iface.SelectedIndex] : "lanplus",
            Port = _s.Port,
            TimeoutSeconds = _s.TimeoutSeconds
        };
    }

    private void SaveSettings()
    {
        if (!_demo && !_s.Save())
            MessageBox.Show(this, "配置保存失败，请检查配置目录和日志。", "保存失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
    }

    private void PersistConnection()
    {
        if (_demo) return;
        _s.Host = _host.Text.Trim();
        _s.User = _user.Text.Trim();
        _s.Password = _s.SavePassword ? _pw.Text : "";
        _s.Interface = _iface.Items[_iface.SelectedIndex];
        SaveSettings();
    }

    private CancellationTokenSource _reading;
    private bool _closeRequested;

    private void ResetConnection()
    {
        if (_demo) return;
        _reading?.Cancel();
        _connected = false;
        _cardManual.Hint = "";
        _btnTest.Text = "连接并读取";
        _model = _firmware = "";
        _pollTimer.Stop();
        _connPill.Set("未连接", Theme.TextFaint);
        _statusRight.Text = "";
        SetStatus("填写连接信息后即可应用", Theme.TextDim);
        UpdateSensorViews(new());
        UpdateFanView(new());
        _emptyTitle.Text = "连接 iDRAC 后可查看各风扇转速";
    }

    private readonly bool _demo;

    /// <summary>--demo renders captured ipmitool output so the UI can be reviewed without a BMC.</summary>
    private void LoadDemoData()
    {
        _connected = true;
        _model = SensorParser.ParseMachineModel(ReadSample("sample.fru"));
        _firmware = SensorParser.ParseFirmwareVersion(ReadSample("sample.mc"));
        _connPill.Set("演示模式", Theme.Warn);
        _statusRight.Text = $"{_model} · {_firmware} · 离线";
        SetStatus("演示模式 · 仅读取本地快照", Theme.Warn);

        var sensors = SensorParser.ParseSensors(ReadSample("sample.sensor"));
        var fans = SensorParser.ParseFans(ReadSample("sample.fans"));
        _cardConn.Enabled = false;
        _btnRefresh.Enabled = false;
        UpdateSensorViews(sensors);
        UpdateFanView(fans);
        AppendLog("已载入演示数据（真实 R730xd 输出快照）", Theme.Warn);
    }

    private static string ReadSample(string name)
    {
        using var stream = typeof(MainForm).Assembly.GetManifestResourceStream(name);
        if (stream == null) return "";
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    private void ApplyPollInterval()
    {
        _pollTimer.Interval = Math.Max(3, _s.RefreshSeconds) * 1000;
        if (!_demo && _connected && !_busy && _reading == null && _s.AutoPoll) _pollTimer.Start();
        else _pollTimer.Stop();
    }

    // ================================================================ connection

    private bool PrepareConnection()
    {
        if (_demo)
        {
            SetStatus("演示模式 · 未发送命令", Theme.Warn);
            return false;
        }
        SyncConnection();
        if (!_ipmi.Connection.IsUsable || string.IsNullOrEmpty(_pw.Text) ||
            Uri.CheckHostName(_ipmi.Connection.Host) == UriHostNameType.Unknown)
        {
            var field = Uri.CheckHostName(_ipmi.Connection.Host) == UriHostNameType.Unknown ? _host :
                string.IsNullOrWhiteSpace(_user.Text) ? _user : _pw;
            field.Box.Focus();
            SetStatus($"请填写有效的{field.AccessibleName}", Theme.Warn);
            return false;
        }
        return true;
    }

    private Task TestConnectionAsync() => PollAsync(silent: false, test: true);

    private static string ShortError(IpmiResult r)
    {
        var text = (r.StdErr ?? "").Trim();
        if (text.Length == 0) text = (r.StdOut ?? "").Trim();
        if (text.Length == 0) text = $"ipmitool 退出码 {r.ExitCode}";
        var firstLine = text.Split('\n').FirstOrDefault(l => l.Trim().Length > 0)?.Trim() ?? text;
        return firstLine.Length > 160 ? firstLine[..160] + "…" : firstLine;
    }

    // ================================================================ polling

    private async Task PollAsync(bool silent, bool test = false)
    {
        if (_busy || _closeRequested || _reading != null || !PrepareConnection()) return;
        _pollTimer.Stop();
        using var read = new CancellationTokenSource();
        _reading = read;
        var token = read.Token;
        _btnTest.Enabled = _btnRefresh.Enabled = false;
        if (!silent)
        {
            _btnTest.Text = "读取中…";
            _emptyTitle.Text = "正在读取 iDRAC…";
            SetStatus("正在读取 iDRAC…", Theme.TextDim);
        }
        try
        {
            if (test || !_connected)
            {
                var mc = await _ipmi.TestAsync(token);
                token.ThrowIfCancellationRequested();
                if (!mc.Ok) throw new IOException(ShortError(mc));
                _firmware = SensorParser.ParseFirmwareVersion(mc.StdOut);
                var fru = await _ipmi.ReadFruAsync(token);
                token.ThrowIfCancellationRequested();
                _model = fru.Ok ? SensorParser.ParseMachineModel(fru.StdOut) : "";
                PersistConnection();
            }

            var result = await _ipmi.ReadSensorsAsync(token);
            token.ThrowIfCancellationRequested();
            if (!result.Ok) throw new IOException(ShortError(result));
            var sensors = SensorParser.ParseSensors(result.StdOut);
            if (sensors.Count == 0) throw new IOException("没有可读取的传感器");
            var fans = await _ipmi.ReadFanSensorsAsync(token);
            token.ThrowIfCancellationRequested();
            UpdateSensorViews(sensors);
            UpdateFanView(fans.Ok ? SensorParser.ParseFans(fans.StdOut) : new());
            _connected = true;
            _btnTest.Text = "重新连接";
            _connPill.Set(string.IsNullOrEmpty(_model) ? "已连接" : _model, Theme.Good);
            _statusRight.Text = $"{_ipmi.Connection.Host} · {_firmware}";
            if (!fans.Ok) SetStatus("风扇读取失败：" + ShortError(fans), Theme.Warn);
            else if (!silent) SetStatus($"已刷新 · {sensors.Count} 个传感器", Theme.Good);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex)
        {
            if (!token.IsCancellationRequested)
            {
                ResetConnection();
                SetStatus("读取失败：" + ex.Message, Theme.Danger);
                Log.Error("读取失败", ex);
            }
        }
        finally
        {
            _reading = null;
            _btnTest.Text = _connected ? "重新连接" : "连接并读取";
            _btnTest.Enabled = _btnRefresh.Enabled = !_busy;
            FinishOperation();
        }
    }

    private void UpdateSensorViews(List<SensorReading> sensors)
    {
        var temps = sensors.Where(s => s.IsTemperature && s.Value.HasValue).ToList();
        var inlet = temps.FirstOrDefault(t => t.Name.Contains("Inlet", StringComparison.OrdinalIgnoreCase));
        var exhaust = temps.FirstOrDefault(t => t.Name.Contains("Exhaust", StringComparison.OrdinalIgnoreCase));
        var cpuTemps = temps.Where(t => t.Name.StartsWith("CPU", StringComparison.OrdinalIgnoreCase) ||
            t.Name == "Temp" || t.Name.StartsWith("Temp #", StringComparison.Ordinal)).ToList();
        double? cpuMax = cpuTemps.Count > 0 ? cpuTemps.Max(t => t.Value) : null;
        var power = sensors.FirstOrDefault(s => s.IsPower && s.Value.HasValue);

        _summary[0].Text = cpuMax.HasValue ? $"{cpuMax:0.#} °C" : "—";
        _summary[1].Text = power != null ? $"{power.Display} W" : "—";
        _summary[2].Text = inlet != null ? $"{inlet.Display} °C" : "—";
        _summary[3].Text = exhaust != null ? $"{exhaust.Display} °C" : "—";
        _summary[0].ForeColor = Theme.TempColor(cpuMax);
        _summary[2].ForeColor = Theme.TempColor(inlet?.Value);
        _summary[3].ForeColor = Theme.TempColor(exhaust?.Value);

        UpdateSensorGrid(sensors);
    }

    // ================================================================ fans

    private sealed class FanRow
    {
        public int Index;
        public Card Card;
        public Rotor Icon;
        public Label Name, Rpm;
        public FanSlider Slider;
        public AccentButton Apply;

        public void Layout(Func<int, int> s)
        {
            int mid = Card.Height / 2;
            int start = Card.Width < s(600) ? s(158) : s(192);
            int right = Card.Width - s(100);
            Icon.SetBounds(s(16), mid - s(15), s(30), s(30));
            Name.SetBounds(s(58), mid - s(23), start - s(60), s(23));
            Rpm.SetBounds(s(58), mid, start - s(60), s(22));
            Slider.SetBounds(start, mid - s(17), Math.Max(1, right - start - s(15)), s(34));
            Apply.SetBounds(right, mid - s(17), s(84), s(34));
        }

        public void SetRpm(int? rpm, string status)
        {
            Apply.Enabled = Slider.Enabled = rpm.HasValue;
            Rpm.Text = rpm.HasValue ? $"{rpm.Value:N0} RPM" : "无读数";
            Icon.ForeColor = rpm.HasValue ? Theme.StatusColor(status) : Theme.TextFaint;
            if (rpm.HasValue && status.Length > 0 && !status.Equals("ok", StringComparison.OrdinalIgnoreCase))
                Name.Text = $"风扇 {Index + 1} · {status}";
            else Name.Text = $"风扇 {Index + 1}";
        }
    }

    private void EnsureFanRows(int count)
    {
        count = Math.Clamp(count, 0, 16);
        while (_fanRows.Count < count)
        {
            int index = _fanRows.Count;
            var row = new FanRow { Index = index };

            row.Card = new Card { Height = S(70), Margin = new Padding(0, 0, 0, S(6)) };
            row.Icon = new Rotor { BackColor = Theme.Surface };
            row.Name = MakeLabel($"风扇 {index + 1}", 10f, Theme.Text, FontStyle.Bold);
            row.Rpm = MakeLabel("无读数", 9f, Theme.TextDim);
            row.Slider = new FanSlider { Minimum = 1, Maximum = 100, Value = _sliderAll.Value, AccessibleName = $"风扇 {index + 1} 目标百分比" };
            row.Apply = new AccentButton { Enabled = false, Text = "应用", AccessibleName = $"应用到风扇 {index + 1}", Variant = ButtonVariant.Ghost, Height = S(34), Width = S(96) };


            row.Apply.Click += async (s, e) => await ApplySpeedAsync(row.Slider.Value, row.Index);

            row.Card.Controls.AddRange(new Control[] { row.Icon, row.Name, row.Rpm, row.Slider, row.Apply });
            row.Card.Resize += (s, e) => row.Layout(S);
            row.Card.HandleCreated += (s, e) => row.Layout(S);

            _fanRows.Add(row);
            _fanFlow.Controls.Add(row.Card);
        }

        while (_fanRows.Count > count)
        {
            var row = _fanRows[^1];
            _fanRows.RemoveAt(_fanRows.Count - 1);
            _fanFlow.Controls.Remove(row.Card);
            row.Card.Dispose();
        }


        ResizeFanRows();
    }

    private void ResizeFanRows()
    {
        int gap = S(6);
        int height = Math.Clamp(_fanFlow.Height / 6 - gap, S(58), S(92));
        int gutter = _fanRows.Count * (height + gap) > _fanFlow.Height ? S(20) : 0;
        int width = Math.Max(S(320), _fanFlow.Width - gutter - S(2));
        _fanFlow.SuspendLayout();
        foreach (var row in _fanRows)
        {
            row.Card.Size = new Size(width, height);
            row.Layout(S);
        }
        _fanFlow.ResumeLayout();
    }

    private void UpdateFanView(List<FanReading> fans)
    {
        _emptyFans.Visible = fans.Count == 0;
        _fanFlow.Visible = fans.Count > 0;
        _emptyTitle.Text = "未读到风扇，请检查连接后重试";
        _fanHeading.Text = fans.Count == 0 ? "单独调速" : $"单独调速    ({fans.Count})";
        EnsureFanRows(fans.Count == 0 ? 0 : fans.Max(f => f.Index) + 1);
        foreach (var row in _fanRows)
        {
            var fan = fans.FirstOrDefault(f => f.Index == row.Index);
            row.SetRpm(fan?.Rpm, fan?.Status ?? "");
        }
    }

    // ================================================================ fan commands

    private Task ApplyAllAsync(int percent) => ApplySpeedAsync(percent, null);
    private Task RestoreAutoAsync() => ApplySpeedAsync(null, null);

    private async Task ApplySpeedAsync(int? percent, int? selector)
    {
        if (_busy || _closeRequested || !PrepareConnection()) return;
        var target = selector.HasValue ? $"风扇 {selector + 1}" : "全部风扇";
        var action = percent.HasValue ? $"{target}设为 {percent}%" : "恢复 iDRAC 自动调速";
        _busy = true;
        _pollTimer.Stop();
        try
        {
            if (percent.HasValue && MessageBox.Show(this,
                $"{_ipmi.Connection.Host} · {action}？\n\n整机将进入手动模式，关闭程序后仍生效。风扇不会随温度自动提速，转速过低可能导致过热。请确认散热足够。",
                "确认固定转速", MessageBoxButtons.OKCancel, MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2) != DialogResult.OK) return;

            _reading?.Cancel();
            _cardConn.Enabled = _cardManual.Enabled = _fanFlow.Enabled = _cardPresets.Enabled = false;
            _btnRefresh.Enabled = false;
            SetStatus("正在应用，请稍候…", Theme.Warn);
            if (percent.HasValue)
            {
                var result = await _ipmi.ApplyFixedAsync(percent.Value, selector);
                if (!result.Ok)
                {
                    ReportFailure(result.Error, result.AutoRestored);
                    return;
                }
                foreach (var row in _fanRows)
                    if (!selector.HasValue || selector == row.Index) row.Slider.Value = percent.Value;
            }
            else
            {
                var result = await _ipmi.RestoreAutoModeAsync();
                if (!result.Ok) { ReportFailure(ShortError(result), false); return; }
            }

            PersistConnection();
            _connected = true;
            _btnTest.Text = "重新连接";
            _connPill.Set(string.IsNullOrEmpty(_model) ? "已连接" : _model, Theme.Good);
            _statusRight.Text = _ipmi.Connection.Host;
            _cardManual.Hint = percent == null ? "已恢复自动" :
                selector == null ? $"已应用 {percent}%" : "已单独调速";
            if (_fanRows.Count == 0) _emptyTitle.Text = "读取风扇后可单独调速";
            string message = $"iDRAC 已接受命令 · {action}";
            SetStatus(message, Theme.Good);
            Log.Info(message);
        }
        catch (Exception ex) { ReportFailure(ex.Message, false); }
        finally
        {
            _busy = false;
            _cardConn.Enabled = _cardManual.Enabled = _fanFlow.Enabled = _cardPresets.Enabled = true;
            _btnTest.Enabled = _btnRefresh.Enabled = _reading == null;
            FinishOperation();
        }
    }

    private void ReportFailure(string error, bool restored)
    {
        _closeRequested = false;
        _cardManual.Hint = restored ? "已恢复自动" : "状态未知";
        var message = restored ? "应用失败，已恢复自动调速" : "无法确认风扇状态，请检查 iDRAC 并恢复自动调速";
        SetStatus(message, Theme.Danger);
        Log.Error(message + " · " + error);
        MessageBox.Show(this, message + "\n\n" + error, "调速失败", MessageBoxButtons.OK, MessageBoxIcon.Error);
    }

    // ================================================================ presets

    private void RebuildPresetButtons()
    {
        _presetFlow.AutoScrollPosition = Point.Empty;
        foreach (Control c in _presetFlow.Controls.Cast<Control>().ToList())
            c.Dispose();
        _presetFlow.Controls.Clear();

        if (_s.Presets.Count == 0) _deletingPreset = false;
        _managePresets.Enabled = _s.Presets.Count > 0;
        _managePresets.Text = _deletingPreset ? "取消删除" : "删除预设";
        _btnSavePreset.Enabled = !_deletingPreset;
        foreach (var preset in _s.Presets)
        {
            var btn = new AccentButton { Tag = preset.All, Text = $"{preset.Name}   {preset.All}%", Variant = ButtonVariant.Subtle, Height = S(34) };
            if (_deletingPreset) btn.Text = "删除 " + btn.Text;
            _tips.SetToolTip(btn, btn.Text);
            var captured = preset;
            btn.Click += (s, e) =>
            {
                if (!_deletingPreset)
                {
                    _tabs.SelectedIndex = 0;
                    _sliderAll.Value = captured.All;
                    SetStatus($"已选择 {captured.All}% · 点击应用后生效", Theme.TextDim);
                    return;
                }
                if (MessageBox.Show($"删除预设「{captured.Name}」？", "删除预设",
                        MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                _deletingPreset = false;
                _s.Presets.Remove(captured);
                SaveSettings();
                RebuildPresetButtons();
            };
            _presetFlow.Controls.Add(btn);
        }

        LayoutPresetButtons();
        HighlightPreset();
    }

    private void SaveCurrentAsPreset()
    {
        var name = PromptDialog.Ask(this, $"保存 {_sliderAll.Value}% 为预设", "预设名称", "自定义");
        if (string.IsNullOrWhiteSpace(name)) return;

        _s.Presets.Add(new PresetDto { Name = name.Trim(), All = _sliderAll.Value });
        SaveSettings();
        RebuildPresetButtons();
        _presetFlow.ScrollControlIntoView(_presetFlow.Controls[^1]);
        SetStatus($"已保存预设「{name.Trim()}」", Theme.Good);
    }

    private void OnLogLine(string line)
    {
        if (IsDisposed) return;
        if (InvokeRequired) { BeginInvoke(new Action<string>(OnLogLine), line); return; }
        AppendLog(line, line.Contains("[ERR") ? Theme.Danger : line.Contains("[WARN") ? Theme.Warn : Theme.TextDim);
    }

    private void AppendLog(string message, Color color)
    {
        if (_logBox.IsDisposed) return;
        if (InvokeRequired) { BeginInvoke(new Action<string, Color>(AppendLog), message, color); return; }

        if (_logBox.TextLength > 200_000) _logBox.Clear();

        _logBox.SelectionStart = _logBox.TextLength;
        _logBox.SelectionLength = 0;
        _logBox.SelectionColor = color;
        _logBox.AppendText(message + Environment.NewLine);
        _logBox.SelectionColor = _logBox.ForeColor;
        _logBox.ScrollToCaret();
    }

    private void SetStatus(string text, Color color)
    {
        if (IsDisposed) return;
        if (InvokeRequired) { BeginInvoke(new Action<string, Color>(SetStatus), text, color); return; }
        _statusLeft.Text = text;
        _statusLeft.ForeColor = color;
    }

    private void OpenIdrac()
    {
        var host = _host.Text.Trim();
        if (Uri.CheckHostName(host) == UriHostNameType.Unknown) { SetStatus("请填写有效的 iDRAC 地址", Theme.Warn); return; }
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("https://" + host) { UseShellExecute = true }); }
        catch (Exception ex) { SetStatus("无法打开浏览器：" + ex.Message, Theme.Danger); }
    }

    private void OpenFolder(string path)
    {
        try
        {
            Directory.CreateDirectory(path);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = true });
        }
        catch (Exception ex) { SetStatus("无法打开目录：" + ex.Message, Theme.Danger); }
    }

    private void FinishOperation()
    {
        if (_busy || _reading != null) return;
        if (_closeRequested) Close();
        else ApplyPollInterval();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        _pollTimer.Stop();
        if (_busy || _reading != null)
        {
            e.Cancel = true;
            _closeRequested = true;
            _reading?.Cancel();
            SetStatus("操作完成后将自动关闭", Theme.Warn);
            return;
        }
        base.OnFormClosing(e);
        if (e.Cancel) return;
        Log.Line -= OnLogLine;
        _pollTimer.Dispose();
        _tips.Dispose();
    }

    private void FitToScreen()
    {
        var wa = Screen.FromControl(this).WorkingArea;
        int maxW = Math.Max(S(850), wa.Width - S(24));
        int maxH = Math.Max(S(520), wa.Height - (Height - ClientSize.Height) - S(16));

        ClientSize = new Size(Math.Min(S(1120), maxW), Math.Min(S(768), maxH));
        MinimumSize = SizeFromClientSize(new Size(Math.Min(S(850), ClientSize.Width), Math.Min(S(520), ClientSize.Height)));
        _left.Width = ClientSize.Width >= S(1060) ? S(332) : S(310);

        Location = new Point(
            wa.Left + Math.Max(0, (wa.Width - Width) / 2),
            wa.Top + Math.Max(0, (wa.Height - Height) / 2));
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        FitToScreen();
        ResizeLeftCards();
        ResizeFanRows();
        if (!_demo) (_host.Text.Length == 0 ? _host.Box : _pw.Box).Focus();
        if (!_demo && !string.IsNullOrWhiteSpace(_s.Host))
            SetStatus($"已加载配置：{_s.Host} · 可直接应用或读取风扇", Theme.TextDim);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.KeyCode == Keys.F5) _ = PollAsync(silent: false);
    }
}

/// <summary>Minimal themed text prompt.</summary>
internal static class PromptDialog
{
    public static string Ask(Form owner, string title, string label, string initial)
    {
        int S(int value) => Dpi.Px(owner, value);
        using var form = new Form
        {
            Text = title,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            StartPosition = FormStartPosition.CenterParent,
            BackColor = Theme.Surface,
            ForeColor = Theme.Text,
            AutoScaleMode = AutoScaleMode.None,
            ClientSize = new Size(S(400), S(162)),
            MaximizeBox = false,
            MinimizeBox = false,
            ShowInTaskbar = false,
            Font = Theme.F(9f)
        };

        form.HandleCreated += (_, _) => DarkTitleBar.Apply(form.Handle);
        var lbl = new Label { Text = label, ForeColor = Theme.TextDim, Location = new Point(S(20), S(16)), AutoSize = true };
        var input = new TextInput { Text = initial, Bounds = new Rectangle(S(20), S(42), S(360), S(38)) };
        input.Box.AccessibleName = label;
        var ok = new AccentButton { Text = "保存", DialogResult = DialogResult.OK, Bounds = new Rectangle(S(190), S(106), S(90), S(36)) };
        var cancel = new AccentButton { Text = "取消", DialogResult = DialogResult.Cancel, Variant = ButtonVariant.Ghost, Bounds = new Rectangle(S(290), S(106), S(90), S(36)) };
        input.TextChanged += (_, _) => ok.Enabled = !string.IsNullOrWhiteSpace(input.Text);
        form.Shown += (_, _) => { input.Box.Focus(); input.Box.SelectAll(); };
        form.AcceptButton = ok;
        form.CancelButton = cancel;
        form.Controls.AddRange([lbl, input, ok, cancel]);

        return form.ShowDialog(owner) == DialogResult.OK ? input.Text : null;
    }
}

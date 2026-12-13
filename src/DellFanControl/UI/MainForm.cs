using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using DellFanControl.UI;

namespace DellFanControl;

public partial class MainForm : Form
{
    private readonly AppSettings _s;
    private readonly IpmiClient _ipmi = new();
    // header
    private Panel _header;
    private Label _title, _subtitle;
    private StatusPill _connPill;
    private AccentButton _btnRefresh;

    // left column
    private Panel _left;
    private FlowLayoutPanel _leftFlow;
    private Card _cardConn, _cardManual, _cardPresets;
    private TextInput _host, _user, _pw;
    private SegmentedTabs _iface;
    private AccentButton _btnTest, _btnOpenIdrac;
    private FanSlider _sliderAll;
    private DarkNumber _numAll;
    private AccentButton _btnApplyAll, _btnAuto;
    private Label _manualHint;
    private Panel _presetFlow;
    private AccentButton _btnSavePreset, _managePresets;
    private bool _deletingPreset;

    // right column
    private Panel _right, _pageHost;
    private SegmentedTabs _tabs;
    private Panel _pageFans, _pageSensors, _pageSettings, _pageLog;

    // fans page
    private FlowLayoutPanel _fanFlow;
    private Panel _emptyFans;
    private Label _emptyTitle, _fanHeading;
    private readonly Label[] _summary = new Label[4];
    private readonly List<FanRow> _fanRows = new();

    // sensors page
    private DataGridView _sensorGrid;

    // settings page
    private DarkNumber _numPoll, _numTimeout;
    private ToggleSwitch _tgAutoPoll, _tgSavePw;
    private Label _lblAbout;

    // log page
    private RichTextBox _logBox;

    // status bar
    private Panel _statusBar;
    private Label _statusLeft, _statusRight;
    private ToolTip _tips;

    // runtime state
    private readonly System.Windows.Forms.Timer _pollTimer = new();
    private bool _busy;
    private bool _connected;
    private string _model = "";
    private string _firmware = "";
    private Icon _appIcon;

    public MainForm(string[] args)
    {
        _demo = args.Any(a => a.Equals("--demo", StringComparison.OrdinalIgnoreCase));
        _s = _demo ? new AppSettings() : AppSettings.Load();

        SuspendLayout();
        BuildUi();
        ResumeLayout(true);

        LoadSettingsIntoUi();
        BindSettings();

        Log.Line += OnLogLine;
        _ipmi.CommandExecuted += cmd => AppendLog("· " + cmd, Theme.TextFaint);

        _pollTimer.Tick += async (s, e) => await PollAsync(silent: true);
        ApplyPollInterval();

        SetStatus("就绪 · 输入 iDRAC 地址和账号后连接", Theme.TextDim);
        var pageArg = args?.FirstOrDefault(a => a.StartsWith("--page=", StringComparison.OrdinalIgnoreCase));
        if (_demo) LoadDemoData();
        if (pageArg != null && int.TryParse(pageArg.AsSpan(7), out int page) && page >= 0 && page < _tabs.Items.Count)
            _tabs.SelectedIndex = page;
    }

    private int S(int v) => Dpi.Px(this, v);

    private readonly List<Action> _layoutActions = new();

    /// <summary>
    /// Cards size their children with absolute coordinates, and WinForms does not lay out
    /// controls that live on a hidden page. Registering every arrange step lets ShowPage()
    /// re-run them once the page really has its final size.
    /// </summary>
    private void RegisterLayout(Action arrange) => _layoutActions.Add(arrange);

    private void RunLayouts()
    {
        foreach (var action in _layoutActions)
        {
            action();
        }
    }

    // ================================================================ ui build

    private void BuildUi()
    {
        Text = "Dell 风扇控制器";
        BackColor = Theme.Bg;
        ForeColor = Theme.Text;
        Font = Theme.F(9f);
        ClientSize = new Size(S(1120), S(768));
        MinimumSize = new Size(S(850), S(530));
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleMode = AutoScaleMode.None; // all sizing goes through S() / Dpi.Px
        DoubleBuffered = true;
        KeyPreview = true;

        HandleCreated += (s, e) => DarkTitleBar.Apply(Handle);

        try { _appIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
        if (_appIcon != null) Icon = _appIcon;

        _tips = new ToolTip { AutoPopDelay = 12000, InitialDelay = 350 };

        BuildStatusBar();
        BuildHeader();

        _left = new Panel { Dock = DockStyle.Left, Width = S(332), BackColor = Theme.Bg, Padding = new Padding(S(14), S(8), S(6), S(12)) };
        _leftFlow = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoScroll = true,
            BackColor = Theme.Bg
        };
        _left.Controls.Add(_leftFlow);

        _left.TabIndex = 0;
        _right = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Bg, Padding = new Padding(S(6), S(8), S(14), S(12)) };
        _right.TabIndex = 1;
        _header.TabIndex = 2;
        _tabs = new SegmentedTabs { Dock = DockStyle.Top, Height = S(42), AccessibleName = "页面" };
        _tabs.SetItems("风扇控制", "传感器", "设置", "日志");
        _tabs.SelectionChanged += (s, e) => ShowPage(_tabs.SelectedIndex);

        _pageHost = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Bg, Padding = new Padding(0, S(10), 0, 0) };
        _pageFans = NewPage(); _pageSensors = NewPage();
        _pageSettings = NewPage(); _pageLog = NewPage();
        _pageHost.Controls.AddRange(new Control[] { _pageFans, _pageSensors, _pageSettings, _pageLog });

        _right.Controls.Add(_pageHost);
        _right.Controls.Add(_tabs);

        Controls.Add(_right);
        Controls.Add(_left);

        BuildConnectionCard();
        BuildPresetsCard();
        BuildSummary();

        BuildFansPage();
        BuildSensorsPage();
        BuildSettingsPage();
        BuildLogPage();

        // Z-order decides dock order in WinForms: the highest index claims its edge first,
        // so the Fill panel must sit at index 0 (docked last, takes what is left).
        Controls.SetChildIndex(_right, 0);
        Controls.SetChildIndex(_left, 1);
        Controls.SetChildIndex(_header, 2);
        Controls.SetChildIndex(_statusBar, 3);

        ShowPage(0);
        _leftFlow.Resize += (s, e) => ResizeLeftCards();
        _leftFlow.HandleCreated += (s, e) => NativeDark.DarkenScrollbars(_leftFlow);
        ClientSizeChanged += (_, _) =>
        {
            ResizeLeftCards();
            if (!IsHandleCreated || _pendingLayout) return;
            _pendingLayout = true;
            BeginInvoke(() =>
            {
                _pendingLayout = false;
                if (IsDisposed) return;
                _leftFlow.PerformLayout();
                _fanFlow.PerformLayout();
            });
        };
    }

    private static Panel NewPage() => new()
    {
        Dock = DockStyle.Fill,
        BackColor = Theme.Bg,
        Visible = false,
        Padding = new Padding(0)
    };

    private void BuildStatusBar()
    {
        _statusBar = new Panel { Dock = DockStyle.Bottom, Height = S(30), BackColor = Theme.Surface, Padding = new Padding(S(16), 0, S(16), 0) };
        _statusLeft = new Label { AutoSize = false, Dock = DockStyle.Fill, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft, ForeColor = Theme.TextDim, Font = Theme.F(8.75f) };
        _statusRight = new Label { AutoSize = false, Dock = DockStyle.Right, Width = S(244), AutoEllipsis = true, TextAlign = ContentAlignment.MiddleRight, ForeColor = Theme.TextFaint, Font = Theme.F(8.75f) };
        _statusBar.Controls.Add(_statusLeft);
        _statusBar.Controls.Add(_statusRight);
        Controls.Add(_statusBar);
    }

    private void BuildHeader()
    {
        _header = new Panel { Dock = DockStyle.Top, Height = S(72), BackColor = Theme.Bg };
        _title = new Label { AutoSize = true, Text = "Dell 风扇控制器", Font = Theme.F(16f, FontStyle.Bold), ForeColor = Theme.Text };
        _subtitle = new Label { AutoSize = true, Text = "PowerEdge   /   iDRAC", Font = Theme.F(8.75f), ForeColor = Theme.TextFaint };
        _connPill = new StatusPill { Height = S(26) };
        _btnRefresh = new AccentButton { Text = "刷新传感器", Variant = ButtonVariant.Subtle, Width = S(112), Height = S(34) };
        _btnRefresh.Click += async (s, e) => await PollAsync(silent: false);

        _header.Controls.AddRange(new Control[] { _title, _subtitle, _connPill, _btnRefresh });
        _header.Controls.Add(new Rotor { Bounds = new Rectangle(S(16), S(14), S(44), S(44)), ForeColor = Theme.Accent });
        _tips.SetToolTip(_btnRefresh, "刷新传感器和风扇读数 (F5)");
        _header.Resize += (s, e) => LayoutHeader();
        LayoutHeader();
        Controls.Add(_header);
    }

    private void LayoutHeader()
    {
        int y = S(16);
        _title.Location = new Point(S(70), y - S(4));
        _subtitle.Location = new Point(S(71), y + _title.PreferredHeight - S(2));
        _btnRefresh.Location = new Point(_header.Width - S(16) - _btnRefresh.Width, y + S(6));
        _connPill.Width = S(170);
        _connPill.Location = new Point(_btnRefresh.Left - S(10) - _connPill.Width, y + S(10));
    }

    // ---------------------------------------------------------------- cards

    private void BuildConnectionCard()
    {
        _cardConn = new Card { Title = "连接服务器", Height = S(280), Margin = new Padding(0, 0, 0, S(10)) };
        _cardConn.TitleFont = Theme.F(10.5f, FontStyle.Bold);

        var l1 = MakeLabel("iDRAC 地址 / 主机名", 8.5f, Theme.TextDim);
        _host = new TextInput { Placeholder = "192.168.1.100", Height = S(36) };
        var l2 = MakeLabel("用户名", 8.5f, Theme.TextDim);
        var l3 = MakeLabel("密码", 8.5f, Theme.TextDim);
        _user = new TextInput { Placeholder = "root", Height = S(36) };
        _pw = new TextInput { Placeholder = "输入密码", Height = S(36), PasswordChar = '●' };
        var l4 = MakeLabel("IPMI 接口", 8.5f, Theme.TextDim);

        _iface = new SegmentedTabs { Height = S(34) };
        _host.AccessibleName = _host.Box.AccessibleName = "iDRAC 地址或主机名";
        _user.AccessibleName = _user.Box.AccessibleName = "用户名";
        _pw.AccessibleName = _pw.Box.AccessibleName = "密码";
        _iface.AccessibleName = "IPMI 接口";
        _iface.SetItems("lanplus", "lan");
        _iface.Font = Theme.F(8.5f, FontStyle.Bold);

        _btnTest = new AccentButton { Text = "连接并读取", Variant = ButtonVariant.Subtle, Height = S(34) };
        _btnTest.Click += async (s, e) => await TestConnectionAsync();
        _btnOpenIdrac = new AccentButton { Text = "打开 iDRAC", Variant = ButtonVariant.Ghost, Height = S(34) };
        _btnOpenIdrac.Click += (s, e) => OpenIdrac();

        _cardConn.Controls.AddRange(new Control[]
        {
            l1, _host, l2, l3, _user, _pw, l4, _iface, _btnTest, _btnOpenIdrac
        });

        void Arrange()
        {
            int pad = S(16);
            int w = _cardConn.Width - pad * 2;
            int y = _cardConn.ContentTop;

            l1.Location = new Point(pad, y); l1.Width = w;
            _host.SetBounds(pad, y + S(18), w, S(36));
            y += S(62);

            int half = (w - S(10)) / 2;
            l2.Location = new Point(pad, y); l2.Width = half;
            l3.Location = new Point(pad + half + S(10), y); l3.Width = half;
            _user.SetBounds(pad, y + S(18), half, S(36));
            _pw.SetBounds(pad + half + S(10), y + S(18), half, S(36));
            y += S(60);

            l4.Location = new Point(pad, y); l4.Width = w;
            _iface.SetBounds(pad, y + S(18), w, S(34));
            y += S(60);

            int bw = (w - S(8)) / 2;
            _btnTest.SetBounds(pad, y, bw, S(34));
            _btnOpenIdrac.SetBounds(pad + bw + S(8), y, bw, S(34));
        }

        _cardConn.Resize += (s, e) => Arrange();
        RegisterLayout(Arrange);
        _cardConn.HandleCreated += (s, e) => Arrange();
        _leftFlow.Controls.Add(_cardConn);
        _cardConn.TabIndex = 0;
        _host.TabIndex = 0;
        _user.TabIndex = 1;
        _pw.TabIndex = 2;
    }

    private void BuildSummary()
    {
        var card = new Card { Title = "服务器读数", Height = S(154), Margin = Padding.Empty };
        string[] names = ["CPU 最高温度", "整机功耗", "进风温度", "排风温度"];
        for (int i = 0; i < names.Length; i++)
        {
            var caption = MakeLabel(names[i], 8.75f, Theme.TextFaint);
            var value = MakeLabel("—", 13f, Theme.Text, FontStyle.Bold);
            _summary[i] = value;
            card.Controls.AddRange([caption, value]);
            int index = i;
            void Arrange()
            {
                int width = (card.Width - S(32)) / 2;
                int x = S(16) + index % 2 * width;
                int y = S(39) + index / 2 * S(52);
                caption.SetBounds(x, y, width, S(20));
                value.SetBounds(x, y + S(19), width, S(27));
            }
            card.Resize += (_, _) => Arrange();
            RegisterLayout(Arrange);
        }
        _leftFlow.Controls.Add(card);
    }

    private void BuildManualCard()
    {
        _cardManual = new Card { Title = "全部风扇目标转速", Dock = DockStyle.Top, Height = S(150) };
        _sliderAll = new FanSlider { Minimum = 1, Maximum = 100, Value = 30, ShowValue = false, AccessibleName = "全部风扇目标百分比" };
        _numAll = MakeNum(1, 100, 30);
        _numAll.TextSize = 18f;
        _numAll.Suffix = "%";
        _numAll.Controls[0].AccessibleName = _numAll.AccessibleName = "目标转速百分比";
        _btnApplyAll = new AccentButton { Text = "应用全部  30%" };
        _btnApplyAll.Click += async (_, _) => await ApplyAllAsync(_sliderAll.Value);
        _btnAuto = new AccentButton { Text = "恢复自动调速", Variant = ButtonVariant.Ghost };
        _btnAuto.Click += async (_, _) => await RestoreAutoAsync();
        _numAll.ValueChanged += (_, _) => _sliderAll.Value = _numAll.Value;
        _sliderAll.ValueChanged += (_, _) =>
        {
            if (_numAll.Value != _sliderAll.Value) _numAll.Value = _sliderAll.Value;
            _btnApplyAll.Text = $"应用全部  {_sliderAll.Value}%";
            _btnSavePreset.Text = $"＋  保存 {_sliderAll.Value}% 为预设";
            HighlightPreset();
        };
        var min = MakeLabel("1%", 8.5f, Theme.TextFaint);
        var max = MakeLabel("100%", 8.5f, Theme.TextFaint);
        max.TextAlign = ContentAlignment.MiddleRight;
        _manualHint = MakeLabel("手动模式下退出仍生效，风扇不会自动提速。", 8.75f, Theme.Warn);
        _cardManual.Controls.AddRange([_numAll, _sliderAll, min, max, _btnApplyAll, _btnAuto, _manualHint]);
        void Arrange()
        {
            int x = _cardManual.Width - S(166);
            _numAll.SetBounds(S(16), S(46), S(124), S(48));
            _sliderAll.SetBounds(S(154), S(44), Math.Max(1, x - S(172)), S(34));
            min.SetBounds(_sliderAll.Left, S(77), S(42), S(18));
            max.SetBounds(_sliderAll.Right - S(46), S(77), S(46), S(18));
            _btnApplyAll.SetBounds(x, S(24), S(150), S(46));
            _btnAuto.SetBounds(x, S(80), S(150), S(40));
            _manualHint.SetBounds(S(16), S(106), Math.Max(1, x - S(22)), S(30));
        }
        _cardManual.Resize += (_, _) => Arrange();
        RegisterLayout(Arrange);
        _pageFans.Controls.Add(_cardManual);
    }

    private void BuildPresetsCard()
    {
        _cardPresets = new Card { Title = "整机预设", Height = S(182), Margin = new Padding(0, 0, 0, S(10)) };
        _presetFlow = new Panel { AutoScroll = true, BackColor = Theme.Surface };
        _presetFlow.HandleCreated += (s, e) => NativeDark.DarkenScrollbars(_presetFlow);
        _btnSavePreset = new AccentButton { Text = "＋  保存 30% 为预设", Variant = ButtonVariant.Ghost, Height = S(30) };
        _btnSavePreset.Click += (_, _) => SaveCurrentAsPreset();
        _managePresets = new AccentButton { Text = "删除预设", Variant = ButtonVariant.Ghost };
        _managePresets.Click += (_, _) =>
        {
            _deletingPreset = !_deletingPreset;
            RebuildPresetButtons();
        };
        _cardPresets.Controls.Add(_managePresets);

        _cardPresets.Controls.AddRange(new Control[] { _presetFlow, _btnSavePreset });

        void Arrange()
        {
            int pad = S(16);
            int w = _cardPresets.Width - pad * 2;
            _managePresets.SetBounds(_cardPresets.Width - pad - S(90), S(8), S(90), S(28));
            _presetFlow.SetBounds(pad, _cardPresets.ContentTop, w, S(86));
            _btnSavePreset.SetBounds(pad, _cardPresets.ContentTop + S(92), w, S(30));
            LayoutPresetButtons();
        }

        _cardPresets.Resize += (s, e) => Arrange();
        RegisterLayout(Arrange);
        _cardPresets.HandleCreated += (s, e) => Arrange();
        _leftFlow.Controls.Add(_cardPresets);
    }

    private void HighlightPreset()
    {
        foreach (AccentButton button in _presetFlow.Controls)
        {
            bool selected = button.Tag is int value && value == _sliderAll.Value;
            button.Variant = _deletingPreset ? ButtonVariant.Danger : selected ? ButtonVariant.Selected : ButtonVariant.Subtle;
            button.Invalidate();
        }
    }

    private void LayoutPresetButtons()
    {
        int gap = S(6);
        int gutter = _presetFlow.Controls.Count > 4 ? S(20) : 0;
        int width = Math.Max(1, (_presetFlow.Width - gutter - gap) / 2);
        _presetFlow.SuspendLayout();
        for (int i = 0; i < _presetFlow.Controls.Count; i++)
        {
            var button = _presetFlow.Controls[i];
            var scroll = _presetFlow.AutoScrollPosition;
            button.SetBounds(i % 2 * (width + gap), scroll.Y + i / 2 * S(40), width, S(34));
        }
        _presetFlow.ResumeLayout();
    }

    private bool _pendingLayout;

    private void ResizeLeftCards()
    {
        int required = _leftFlow.Controls.Cast<Control>().Sum(c => c.Height + c.Margin.Vertical);
        int width = _leftFlow.Width - (required > _leftFlow.Height ? S(20) : S(2));
        width = Math.Max(S(240), width);
        foreach (Control c in _leftFlow.Controls) c.Width = width;
    }

    // ---------------------------------------------------------------- pages

    private void BuildFansPage()
    {
        _fanFlow = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoScroll = true,
            BackColor = Theme.Bg
        };
        _fanHeading = MakeLabel("单独调速", 10.5f, Theme.Text, FontStyle.Bold);
        var targetLabel = MakeLabel("目标转速", 8.75f, Theme.TextDim);
        targetLabel.Width = S(70);
        targetLabel.TextAlign = ContentAlignment.MiddleRight;
        _fanHeading.Controls.Add(targetLabel);
        _fanFlow.VisibleChanged += (_, _) => targetLabel.Visible = _fanFlow.Visible;
        _fanHeading.Resize += (_, _) => targetLabel.SetBounds(_fanHeading.Width - S(188), 0, S(70), _fanHeading.Height);
        targetLabel.Visible = false;
        _fanHeading.Dock = DockStyle.Top;
        _fanHeading.Height = S(48);
        _fanHeading.Padding = new Padding(S(4), 0, 0, 0);
        _emptyFans = new Card { Dock = DockStyle.Fill };
        var rotor = new Rotor { ForeColor = Theme.Accent, BackColor = Theme.Surface };
        _emptyTitle = MakeLabel("连接 iDRAC 后可查看各风扇转速", 11, Theme.Text, FontStyle.Bold);
        _emptyTitle.TextAlign = ContentAlignment.MiddleCenter;
        var connect = new AccentButton { Text = "读取风扇", Variant = ButtonVariant.Subtle };
        connect.Click += async (_, _) => await PollAsync(silent: false);
        _emptyFans.Controls.AddRange([rotor, _emptyTitle, connect]);
        _emptyFans.Resize += (_, _) =>
        {
            int cx = _emptyFans.Width / 2, cy = _emptyFans.Height / 2;
            int size = Math.Clamp(_emptyFans.Height - S(110), S(32), S(96));
            int y = cy - (size + S(100)) / 2;
            rotor.SetBounds(cx - size / 2, y, size, size);
            _emptyTitle.SetBounds(0, y + size + S(10), _emptyFans.Width, S(30));
            connect.SetBounds(cx - S(85), y + size + S(55), S(170), S(36));
        };
        _fanFlow.Visible = false;
        _pageFans.Controls.Add(_fanFlow);
        _pageFans.Controls.Add(_emptyFans);
        _pageFans.Controls.Add(_fanHeading);
        BuildManualCard();
        _fanFlow.Resize += (s, e) => ResizeFanRows();
        _fanFlow.HandleCreated += (s, e) => NativeDark.DarkenScrollbars(_fanFlow);
    }

    private static Label MakeLabel(string text, float size, Color color, FontStyle style = FontStyle.Regular) => new()
    {
        Text = text,
        AutoSize = false,
        Font = Theme.F(size, style),
        ForeColor = color,
        BackColor = Color.Transparent,
        TextAlign = ContentAlignment.MiddleLeft
    };

    private void ShowPage(int index)
    {
        var pages = new[] { _pageFans, _pageSensors, _pageSettings, _pageLog };
        for (int i = 0; i < pages.Length; i++)
        {
            pages[i].Visible = i == index;
            if (!pages[i].Visible) continue;
            pages[i].BringToFront();
            pages[i].PerformLayout();
        }

        RunLayouts();
        if (!IsHandleCreated) return;
        BeginInvoke(new Action(() =>
        {
            RunLayouts();
            ResizeFanRows();
            ResizeLeftCards();
        }));
    }
}

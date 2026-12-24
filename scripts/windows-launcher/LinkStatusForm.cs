using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

// One reusable, modeless window. Closing it hides the window, not the link.
internal sealed class LinkStatusForm : Form
{
    private static readonly Color PageBack = Color.FromArgb(241, 245, 249);
    private static readonly Color TextPrimary = Color.FromArgb(24, 35, 48);
    private static readonly Color TextSecondary = Color.FromArgb(96, 111, 128);
    private static readonly Color CardBorder = Color.FromArgb(222, 231, 241);
    private static readonly Color Divider = Color.FromArgb(234, 240, 247);
    private static readonly Color AccentBlue = Color.FromArgb(45, 103, 224);
    private static readonly Color AccentBluePressed = Color.FromArgb(36, 87, 198);

    private readonly Label headline;
    private readonly Label timing;
    private readonly ProgressBar activity;
    private readonly CheckBox guardianEnabled;
    private readonly CheckBox allowRestart;
    private readonly Label policy;
    private readonly Button primary;
    private readonly Button refresh;
    private readonly Label sessionSummary;
    private readonly Label recoverySummary;
    private string summaryText = "";
    private string fullDiagnosticText = "";
    private readonly LinkLabel detailsToggle;
    private readonly Panel advanced;
    private readonly Label desktopStatus;
    private readonly Label phoneStatus;
    private readonly Label notice;
    private readonly ToolTip hints;
    private readonly StatusIcon statusIcon;
    private readonly TableLayoutPanel body;
    private bool advancedExpanded;
    private bool applying;
    private bool disposing;
    private bool layoutReady;
    private bool updatingWidths;
    private DateTimeOffset operationStart;
    private string currentPhase = "checking";
    private bool working;

    internal LinkStatusForm(Action<string> run, Action<bool> setGuardian, Action<bool> setRestart)
    {
        SuspendLayout();
        Text = "Codex 手机链路";
        Font = new Font("Microsoft YaHei UI", 9.5F);
        BackColor = PageBack;
        ForeColor = TextPrimary;
        AutoScaleDimensions = new SizeF(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(496, 0);
        ClientSize = new Size(480, 320);
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        MaximizeBox = false;
        FormBorderStyle = FormBorderStyle.FixedSingle;
        DoubleBuffered = true;

        var shell = new TableLayoutPanel {
            AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Top,
            Padding = new Padding(0), MinimumSize = new Size(480, 0), Margin = new Padding(0),
            ColumnCount = 1, RowCount = 2, BackColor = PageBack
        };
        shell.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        shell.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        shell.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        body = new TableLayoutPanel {
            AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Top,
            Padding = new Padding(20, 14, 20, 10), Margin = new Padding(0),
            ColumnCount = 1, RowCount = 5, BackColor = PageBack, TabIndex = 0
        };
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (int row = 0; row < 5; row++) body.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        statusIcon = new StatusIcon {
            Size = new Size(40, 40), Margin = new Padding(0, 0, 14, 0),
            Anchor = AnchorStyles.Left, TabStop = false
        };
        headline = new Label {
            AutoSize = true, BackColor = PageBack, ForeColor = TextPrimary, UseMnemonic = false,
            Font = new Font(Font.FontFamily, 17F, FontStyle.Bold), Text = "正在检查连接",
            Margin = new Padding(0, 0, 0, 4), MaximumSize = new Size(320, 0)
        };
        timing = new Label {
            AutoSize = true, BackColor = PageBack, ForeColor = TextSecondary, UseMnemonic = false,
            Font = new Font(Font.FontFamily, 9.25F), Text = "正在读取当前状态",
            Margin = new Padding(0), MaximumSize = new Size(320, 0)
        };
        var titleStack = new TableLayoutPanel {
            AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Top,
            ColumnCount = 1, RowCount = 2, Margin = new Padding(0), BackColor = PageBack
        };
        titleStack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        titleStack.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        titleStack.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        titleStack.Controls.Add(headline, 0, 0);
        titleStack.Controls.Add(timing, 0, 1);

        var header = new TableLayoutPanel {
            AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Top,
            ColumnCount = 2, RowCount = 1, Margin = new Padding(0), BackColor = PageBack
        };
        header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        header.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        header.Controls.Add(statusIcon, 0, 0);
        header.Controls.Add(titleStack, 1, 0);

        activity = new SlimProgressBar {
            Dock = DockStyle.Top, Height = 4, Margin = new Padding(0, 10, 0, 0), Visible = false
        };

        desktopStatus = new StatusPill();
        phoneStatus = new StatusPill();
        var desktopRow = DeviceRow("Codex 桌面", "桥接、桌面接口与会话读取", desktopStatus, false);
        var phoneRow = DeviceRow("手机", "公网连接与前台核验", phoneStatus, true);
        phoneRow.Paint += delegate(object sender, PaintEventArgs args) {
            Control row = (Control)sender;
            Control glyph = row.Controls.Count > 0 ? row.Controls[0] : null;
            int left = glyph == null ? 0 : glyph.Right;
            float scale = args.Graphics.DpiX / 96F;
            using (var pen = new Pen(Divider, Math.Max(1F, scale))) {
                args.Graphics.DrawLine(pen, left, 0.5F * scale, row.ClientSize.Width, 0.5F * scale);
            }
        };
        var deviceCard = new RoundedPanel(16, Color.White, CardBorder) {
            AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Top,
            Padding = new Padding(16, 4, 16, 4), Margin = new Padding(0, 12, 0, 0)
        };
        var deviceStack = new TableLayoutPanel {
            AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Top,
            ColumnCount = 1, RowCount = 2, Margin = new Padding(0), BackColor = Color.White
        };
        deviceStack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        deviceStack.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        deviceStack.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        deviceStack.Controls.Add(desktopRow, 0, 0);
        deviceStack.Controls.Add(phoneRow, 0, 1);
        deviceCard.Controls.Add(deviceStack);

        notice = new NoticeLabel {
            AutoSize = true, MaximumSize = new Size(436, 0), MinimumSize = new Size(436, 0),
            Margin = new Padding(0, 12, 0, 0), Visible = false
        };

        guardianEnabled = new SwitchCheckBox("断线后自动重连", "在后台检测连接并尝试恢复") {
            Enabled = false, TabIndex = 0, Margin = new Padding(0, 0, 0, 2)
        };
        allowRestart = new SwitchCheckBox("允许自动重启 Codex", "仅在重连和服务恢复无效时重启") {
            Enabled = false, TabIndex = 1, Margin = new Padding(0, 0, 0, 2)
        };
        guardianEnabled.CheckedChanged += delegate { if (!applying) setGuardian(guardianEnabled.Checked); };
        allowRestart.CheckedChanged += delegate { if (!applying) setRestart(allowRestart.Checked); };

        var sectionTitle = new Label {
            AutoSize = true, Text = "自动恢复", UseMnemonic = false, BackColor = Color.White,
            Font = new Font(Font.FontFamily, 8.75F, FontStyle.Bold), ForeColor = TextSecondary,
            Margin = new Padding(2, 0, 2, 2)
        };
        policy = new Label {
            AutoSize = true, Text = "自动恢复权限尚未读取。", UseMnemonic = false,
            BackColor = Color.White, ForeColor = TextSecondary,
            Margin = new Padding(2, 2, 2, 6), MaximumSize = new Size(404, 0)
        };
        var separator = new Panel {
            Dock = DockStyle.Top, Height = 1, BackColor = Divider, Margin = new Padding(0, 8, 0, 10)
        };
        var diagnosticTitle = new Label {
            AutoSize = true, Text = "连接诊断", UseMnemonic = false, BackColor = Color.White,
            Font = new Font(Font.FontFamily, 8.75F, FontStyle.Bold), ForeColor = TextSecondary,
            Margin = new Padding(2, 0, 2, 6)
        };
        sessionSummary = new Label {
            AutoSize = true, UseMnemonic = false, BackColor = Color.White, ForeColor = TextSecondary,
            Text = "会话读取：待确认", Margin = new Padding(2, 0, 2, 6), MaximumSize = new Size(404, 0)
        };
        recoverySummary = new Label {
            AutoSize = true, UseMnemonic = false, Visible = false, BackColor = Color.White,
            ForeColor = TextSecondary, Margin = new Padding(2, 0, 2, 6), MaximumSize = new Size(404, 0)
        };
        var fullDiagnostics = new LinkLabel {
            AutoSize = true, Text = "查看完整诊断  ›", UseMnemonic = false, TabIndex = 2,
            LinkBehavior = LinkBehavior.HoverUnderline, LinkColor = AccentBlue,
            ActiveLinkColor = AccentBluePressed, VisitedLinkColor = AccentBlue, BackColor = Color.White,
            Margin = new Padding(2, 6, 0, 0), AccessibleName = "在独立窗口查看完整诊断"
        };
        fullDiagnostics.LinkClicked += delegate { ShowDiagnostics(); };

        var advancedStack = new TableLayoutPanel {
            AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Top,
            ColumnCount = 1, RowCount = 9, Margin = new Padding(0), BackColor = Color.White
        };
        advancedStack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (int row = 0; row < 9; row++) advancedStack.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        advancedStack.Controls.Add(sectionTitle, 0, 0);
        advancedStack.Controls.Add(guardianEnabled, 0, 1);
        advancedStack.Controls.Add(allowRestart, 0, 2);
        advancedStack.Controls.Add(policy, 0, 3);
        advancedStack.Controls.Add(separator, 0, 4);
        advancedStack.Controls.Add(diagnosticTitle, 0, 5);
        advancedStack.Controls.Add(sessionSummary, 0, 6);
        advancedStack.Controls.Add(recoverySummary, 0, 7);
        advancedStack.Controls.Add(fullDiagnostics, 0, 8);

        var advancedPanel = new RoundedPanel(14, Color.White, CardBorder) {
            AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Top,
            Padding = new Padding(16, 10, 16, 10), Margin = new Padding(0, 12, 0, 0),
            Visible = false, AccessibleName = "设置与诊断"
        };
        advancedPanel.Controls.Add(advancedStack);
        advanced = advancedPanel;

        var footer = new TableLayoutPanel {
            AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Top,
            Padding = new Padding(20, 10, 20, 14), Margin = new Padding(0),
            ColumnCount = 3, RowCount = 1, BackColor = PageBack, TabIndex = 1
        };
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        footer.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        detailsToggle = new LinkLabel {
            AutoSize = true, Text = "设置与诊断  ▾", UseMnemonic = false, TabIndex = 0,
            LinkBehavior = LinkBehavior.HoverUnderline, LinkColor = Color.FromArgb(82, 100, 123),
            ActiveLinkColor = AccentBlue, VisitedLinkColor = Color.FromArgb(82, 100, 123),
            Anchor = AnchorStyles.Left, Margin = new Padding(0), Padding = new Padding(0, 8, 0, 8),
            AccessibleName = "展开设置与诊断", AccessibleDescription = "自动重连、重启权限与连接诊断"
        };
        detailsToggle.LinkClicked += delegate { ToggleAdvanced(); };
        refresh = new RoundedButton(Color.White, Color.FromArgb(246, 249, 253), CardBorder, TextPrimary) {
            AutoSize = false, Text = "刷新", TabIndex = 1, Size = new Size(74, 38),
            Padding = new Padding(14, 6, 14, 6), Margin = new Padding(8, 0, 0, 0)
        };
        refresh.Click += delegate { run("Status"); };
        primary = new RoundedButton(AccentBlue, AccentBluePressed, AccentBlue, Color.White) {
            AutoSize = false, Text = "修复连接", TabIndex = 2, Size = new Size(110, 38),
            Padding = new Padding(18, 6, 18, 6), Margin = new Padding(8, 0, 0, 0),
            Font = new Font(Font.FontFamily, 9.5F, FontStyle.Bold)
        };
        primary.Click += delegate { run(primary.Tag as string ?? "Repair"); };
        footer.Controls.Add(detailsToggle, 0, 0);
        footer.Controls.Add(refresh, 1, 0);
        footer.Controls.Add(primary, 2, 0);
        footer.Paint += delegate(object sender, PaintEventArgs args) {
            Control surface = (Control)sender;
            float scale = args.Graphics.DpiX / 96F;
            using (var pen = new Pen(Divider, Math.Max(1F, scale))) {
                args.Graphics.DrawLine(pen, surface.Padding.Left, 0.5F * scale,
                    surface.ClientSize.Width - surface.Padding.Right, 0.5F * scale);
            }
        };

        body.Controls.Add(header, 0, 0);
        body.Controls.Add(activity, 0, 1);
        body.Controls.Add(deviceCard, 0, 2);
        body.Controls.Add(notice, 0, 3);
        body.Controls.Add(advanced, 0, 4);
        shell.Controls.Add(body, 0, 0);
        shell.Controls.Add(footer, 0, 1);
        Controls.Add(shell);

        hints = new ToolTip();
        hints.SetToolTip(primary, "检查并修复连接；必要时可能重启 Codex。");
        hints.SetToolTip(refresh, "重新读取当前连接状态。");
        hints.SetToolTip(desktopStatus, "包含本地桥接、桌面接口与普通会话读取。");
        hints.SetToolTip(phoneStatus, "仅反映手机最近前台核验；后台存活、发送与通话仍需分别确认。");
        hints.SetToolTip(detailsToggle, "自动重连、重启权限及完整检测结果");
        hints.SetToolTip(guardianEnabled, "链路中断时自动恢复服务与连接。");
        hints.SetToolTip(allowRestart, "允许必要时重启 Codex，可能中断当前任务。");
        Disposed += delegate { hints.Dispose(); };
        Resize += delegate {
            if (!disposing && WindowState == FormWindowState.Minimized) Hide();
        };
        FormClosing += delegate(object sender, FormClosingEventArgs args) {
            if (!disposing && args.CloseReason == CloseReason.UserClosing) { args.Cancel = true; Hide(); }
        };

        SetStatus(desktopStatus, "检查中", "checking");
        SetStatus(phoneStatus, "待确认", "unknown");
        SetHeadline("正在检查连接", "checking");
        layoutReady = true;
        ResumeLayout(true);
        PerformLayout();
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        if (layoutReady) UpdateTextWidths();
    }

    private void UpdateTextWidths()
    {
        if (!layoutReady || updatingWidths || body == null) return;
        updatingWidths = true;
        try {
            int contentWidth = body.ClientSize.Width - body.Padding.Horizontal;
            if (contentWidth < 200) contentWidth = Math.Max(200, ClientSize.Width - body.Padding.Horizontal);
            int headerWidth = Math.Max(140, contentWidth - statusIcon.Width - statusIcon.Margin.Horizontal);
            SetMaximumWidth(headline, headerWidth);
            SetMaximumWidth(timing, headerWidth);
            var noticeSize = new Size(contentWidth, 0);
            if (notice.MaximumSize != noticeSize) notice.MaximumSize = noticeSize;
            if (notice.MinimumSize != noticeSize) notice.MinimumSize = noticeSize;
            int advancedWidth = Math.Max(180, contentWidth - advanced.Padding.Horizontal);
            SetMaximumWidth(policy, advancedWidth);
            SetMaximumWidth(sessionSummary, advancedWidth);
            SetMaximumWidth(recoverySummary, advancedWidth);
        } finally {
            updatingWidths = false;
        }
    }

    private static void SetMaximumWidth(Control control, int width)
    {
        if (control == null || width <= 0) return;
        var target = new Size(width, 0);
        if (control.MaximumSize != target) control.MaximumSize = target;
    }

    private static TableLayoutPanel DeviceRow(string title, string subtitle, Label value, bool phone)
    {
        var row = new TableLayoutPanel {
            AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Top,
            ColumnCount = 3, RowCount = 1, Margin = new Padding(0),
            Padding = new Padding(0, 7, 0, 7), BackColor = Color.White,
            AccessibleName = title + "连接状态", AccessibleRole = AccessibleRole.Grouping
        };
        row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        row.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var glyph = new DeviceGlyph(phone) {
            Size = new Size(34, 34), Anchor = AnchorStyles.Left,
            Margin = new Padding(0, 0, 12, 0), TabStop = false, BackColor = Color.White
        };
        var copy = new TableLayoutPanel {
            AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Anchor = AnchorStyles.Left,
            ColumnCount = 1, RowCount = 2, Margin = new Padding(0), BackColor = Color.White
        };
        copy.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        copy.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        copy.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var titleLabel = new Label {
            AutoSize = true, Text = title, UseMnemonic = false, Anchor = AnchorStyles.Left,
            Font = new Font("Microsoft YaHei UI", 10.25F, FontStyle.Bold),
            ForeColor = TextPrimary, BackColor = Color.White, Margin = new Padding(0, 0, 0, 2)
        };
        var subtitleLabel = new Label {
            AutoSize = true, Text = subtitle, UseMnemonic = false, Anchor = AnchorStyles.Left,
            Font = new Font("Microsoft YaHei UI", 8.5F), ForeColor = TextSecondary,
            BackColor = Color.White, Margin = new Padding(0)
        };
        copy.Controls.Add(titleLabel, 0, 0);
        copy.Controls.Add(subtitleLabel, 0, 1);

        value.AutoSize = true;
        value.Anchor = AnchorStyles.Right;
        value.Margin = new Padding(10, 0, 0, 0);
        value.Tag = title + "状态";

        row.Controls.Add(glyph, 0, 0);
        row.Controls.Add(copy, 1, 0);
        row.Controls.Add(value, 2, 0);
        return row;
    }

    private static Color StatusAccent(string state)
    {
        switch (state) {
            case "ready": return Color.FromArgb(29, 134, 97);
            case "error": return Color.FromArgb(187, 80, 71);
            case "checking": return Color.FromArgb(53, 104, 203);
            case "stopped": return Color.FromArgb(104, 118, 136);
            default: return Color.FromArgb(150, 106, 35);
        }
    }

    private static void SetStatus(Label target, string text, string state)
    {
        target.Text = text;
        var pill = target as StatusPill;
        if (pill != null) pill.SetState(state);
        else target.ForeColor = StatusAccent(state);
        string prefix = target.Tag as string;
        target.AccessibleName = !String.IsNullOrEmpty(prefix) ? prefix + "：" + text : text;
        target.AccessibleDescription = text;
    }

    private static string IconStateForPhase(string phase)
    {
        switch (phase) {
            case "ready": return "ready";
            case "failed": return "error";
            case "partial": return "warning";
            case "stopped": return "stopped";
            default: return "checking";
        }
    }

    private void SetHeadline(string text, string phase)
    {
        headline.Text = text ?? "";
        statusIcon.SetState(IconStateForPhase(phase));
    }

    private void ToggleAdvanced()
    {
        advancedExpanded = !advancedExpanded;
        advanced.Visible = advancedExpanded;
        detailsToggle.Text = advancedExpanded ? "设置与诊断  ▴" : "设置与诊断  ▾";
        detailsToggle.AccessibleName = advancedExpanded ? "收起设置与诊断" : "展开设置与诊断";
        PerformLayout();
        UpdateTextWidths();
        PerformLayout();
        if (IsHandleCreated) {
            var workArea = Screen.FromControl(this).WorkingArea;
            Location = new Point(Math.Max(workArea.Left, Math.Min(Left, workArea.Right - Width)),
                Math.Max(workArea.Top, Math.Min(Top, workArea.Bottom - Height)));
        }
    }

    private void ShowNotice(string message)
    {
        ShowNotice(message, "warning");
    }

    private void ShowNotice(string message, string tone)
    {
        notice.Text = message ?? "";
        var view = notice as NoticeLabel;
        if (view != null) view.SetTone(tone);
        notice.Visible = notice.Text.Length > 0;
    }

    private void ShowDiagnostics()
    {
        string detail = fullDiagnosticText ?? "";
        string text = summaryText ?? "";
        if (text.Length > 0 && detail.Length > 0) text += "\r\n\r\n" + detail;
        else if (text.Length == 0) text = detail;
        using (var viewer = new Form {
            Text = "Codex 手机链路 · 完整诊断", StartPosition = FormStartPosition.CenterParent,
            Size = new Size(660, 500), MinimumSize = new Size(520, 360), Font = Font, Icon = Icon,
            ShowInTaskbar = false, MinimizeBox = false, BackColor = PageBack,
            AutoScaleDimensions = new SizeF(96F, 96F), AutoScaleMode = AutoScaleMode.Dpi,
            Padding = new Padding(18)
        }) {
            var card = new RoundedPanel(14, Color.White, CardBorder) {
                Dock = DockStyle.Fill, Padding = new Padding(14), Margin = new Padding(0)
            };
            card.Controls.Add(new TextBox {
                Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, WordWrap = true,
                ScrollBars = ScrollBars.Vertical, BorderStyle = BorderStyle.None,
                BackColor = Color.White, ForeColor = TextPrimary, Font = Font,
                Text = text, AccessibleName = "完整诊断文本"
            });
            viewer.Controls.Add(card);
            viewer.ShowDialog(this);
        }
    }

    private static GraphicsPath RoundedPath(RectangleF bounds, float radius)
    {
        var path = new GraphicsPath();
        float diameter = Math.Max(0F, Math.Min(radius * 2F, Math.Min(bounds.Width, bounds.Height)));
        if (diameter <= 0.1F) {
            path.AddRectangle(bounds);
            return path;
        }
        path.AddArc(bounds.X, bounds.Y, diameter, diameter, 180F, 90F);
        path.AddArc(bounds.Right - diameter, bounds.Y, diameter, diameter, 270F, 90F);
        path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0F, 90F);
        path.AddArc(bounds.X, bounds.Bottom - diameter, diameter, diameter, 90F, 90F);
        path.CloseFigure();
        return path;
    }

    private static Color Mix(Color from, Color to, float amountTo)
    {
        if (amountTo < 0F) amountTo = 0F;
        if (amountTo > 1F) amountTo = 1F;
        return Color.FromArgb(
            (int)Math.Round(from.R + (to.R - from.R) * amountTo),
            (int)Math.Round(from.G + (to.G - from.G) * amountTo),
            (int)Math.Round(from.B + (to.B - from.B) * amountTo));
    }

    private sealed class RoundedPanel : Panel
    {
        private readonly int radius;
        private readonly Color fillColor;
        private readonly Color borderColor;

        internal RoundedPanel(int radius, Color fillColor, Color borderColor)
        {
            this.radius = radius;
            this.fillColor = fillColor;
            this.borderColor = borderColor;
            BackColor = fillColor;
            DoubleBuffered = true;
            ResizeRedraw = true;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            e.Graphics.Clear(Parent != null ? Parent.BackColor : PageBack);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            float scale = e.Graphics.DpiX / 96F;
            float border = Math.Max(1F, scale);
            float width = Math.Max(0F, Width - border);
            float height = Math.Max(0F, Height - border);
            if (width <= 0F || height <= 0F) return;
            var box = new RectangleF(border / 2F, border / 2F, width, height);
            using (var path = RoundedPath(box, radius * scale))
            using (var fill = new SolidBrush(fillColor))
            using (var pen = new Pen(borderColor, border)) {
                e.Graphics.FillPath(fill, path);
                e.Graphics.DrawPath(pen, path);
            }
        }
    }

    private sealed class StatusIcon : Control
    {
        private string state = "checking";
        private Color accent = Color.FromArgb(53, 104, 203);
        private Color tint = Color.FromArgb(232, 240, 255);

        internal StatusIcon()
        {
            DoubleBuffered = true;
            ResizeRedraw = true;
            BackColor = PageBack;
            TabStop = false;
            AccessibleRole = AccessibleRole.Graphic;
            AccessibleName = "链路状态图标";
            AccessibleDescription = "当前状态：检查中";
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        internal void SetState(string value)
        {
            state = value ?? "";
            switch (state) {
                case "ready":
                    accent = Color.FromArgb(29, 134, 97); tint = Color.FromArgb(228, 245, 237); break;
                case "error":
                    accent = Color.FromArgb(187, 80, 71); tint = Color.FromArgb(252, 235, 233); break;
                case "warning":
                    accent = Color.FromArgb(166, 112, 27); tint = Color.FromArgb(255, 244, 224); break;
                case "stopped":
                    accent = Color.FromArgb(104, 118, 136); tint = Color.FromArgb(236, 241, 246); break;
                case "unknown":
                    accent = Color.FromArgb(104, 118, 136); tint = Color.FromArgb(236, 241, 246); break;
                default:
                    accent = Color.FromArgb(53, 104, 203); tint = Color.FromArgb(232, 240, 255); break;
            }
            AccessibleDescription = "当前状态图标：" + (state == "ready" ? "正常" : state == "error" ? "异常"
                : state == "warning" ? "需要处理" : state == "stopped" ? "已停止"
                : state == "unknown" ? "待确认" : "处理中");
            Invalidate();
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            e.Graphics.Clear(Parent != null ? Parent.BackColor : PageBack);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            float size = Math.Min(Width, Height);
            if (size <= 2F) return;
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            float scale = size / 44F;
            g.TranslateTransform((Width - size) / 2F, (Height - size) / 2F);
            g.ScaleTransform(scale, scale);
            using (var tintBrush = new SolidBrush(tint)) g.FillEllipse(tintBrush, 2F, 2F, 40F, 40F);
            using (var ring = new Pen(accent, 1.9F)) g.DrawEllipse(ring, 2.6F, 2.6F, 38.8F, 38.8F);
            using (var glyph = new Pen(accent, 2.35F)) {
                glyph.StartCap = LineCap.Round;
                glyph.EndCap = LineCap.Round;
                glyph.LineJoin = LineJoin.Round;
                if (state == "ready") {
                    g.DrawLines(glyph, new[] {
                        new PointF(13.5F, 22.8F), new PointF(19.4F, 28.6F), new PointF(30.8F, 16.9F)
                    });
                } else if (state == "error" || state == "warning") {
                    g.DrawLine(glyph, 22F, 12.5F, 22F, 24.2F);
                    using (var dot = new SolidBrush(accent)) g.FillEllipse(dot, 20.35F, 28.2F, 3.3F, 3.3F);
                } else if (state == "stopped") {
                    g.DrawLine(glyph, 17F, 15.5F, 17F, 28.5F);
                    g.DrawLine(glyph, 27F, 15.5F, 27F, 28.5F);
                } else if (state == "unknown") {
                    using (var dot = new SolidBrush(accent)) {
                        g.FillEllipse(dot, 14.2F, 20.4F, 3.2F, 3.2F);
                        g.FillEllipse(dot, 20.4F, 20.4F, 3.2F, 3.2F);
                        g.FillEllipse(dot, 26.6F, 20.4F, 3.2F, 3.2F);
                    }
                } else {
                    g.DrawArc(glyph, 13.5F, 13.5F, 17F, 17F, -65F, 235F);
                    using (var dot = new SolidBrush(accent)) g.FillEllipse(dot, 20.5F, 20.5F, 3F, 3F);
                }
            }
        }
    }

    private sealed class DeviceGlyph : Control
    {
        private readonly bool phone;

        internal DeviceGlyph(bool phone)
        {
            this.phone = phone;
            DoubleBuffered = true;
            ResizeRedraw = true;
            BackColor = Color.White;
            TabStop = false;
            AccessibleRole = AccessibleRole.Graphic;
            AccessibleName = phone ? "手机设备图标" : "桌面设备图标";
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            e.Graphics.Clear(Parent != null ? Parent.BackColor : Color.White);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            float size = Math.Min(Width, Height);
            if (size <= 2F) return;
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            float scale = size / 34F;
            g.TranslateTransform((Width - size) / 2F, (Height - size) / 2F);
            g.ScaleTransform(scale, scale);
            using (var tile = RoundedPath(new RectangleF(1F, 1F, 32F, 32F), 9F))
            using (var tileBrush = new SolidBrush(Color.FromArgb(243, 247, 252)))
            using (var tilePen = new Pen(Color.FromArgb(232, 239, 247), 1F)) {
                g.FillPath(tileBrush, tile);
                g.DrawPath(tilePen, tile);
            }
            using (var pen = new Pen(Color.FromArgb(100, 122, 147), 1.45F)) {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                pen.LineJoin = LineJoin.Round;
                if (phone) {
                    using (var outline = RoundedPath(new RectangleF(11.5F, 7.5F, 11F, 19F), 2.8F))
                        g.DrawPath(pen, outline);
                    g.DrawLine(pen, 15.2F, 10.3F, 18.8F, 10.3F);
                    g.DrawLine(pen, 15.4F, 23.1F, 18.6F, 23.1F);
                } else {
                    using (var screen = RoundedPath(new RectangleF(6F, 9F, 22F, 14F), 2.2F))
                        g.DrawPath(pen, screen);
                    g.DrawLine(pen, 17F, 23F, 17F, 26F);
                    g.DrawLine(pen, 12.5F, 26F, 21.5F, 26F);
                }
            }
        }
    }

    private sealed class StatusPill : Label
    {
        private string state = "unknown";
        private Color accent = Color.FromArgb(150, 106, 35);
        private Color tint = Color.FromArgb(255, 244, 221);
        private Color rim = Color.FromArgb(241, 223, 186);

        internal StatusPill()
        {
            AutoSize = true;
            UseMnemonic = false;
            TabStop = false;
            DoubleBuffered = true;
            ResizeRedraw = true;
            Padding = new Padding(20, 4, 8, 4);
            Font = new Font("Microsoft YaHei UI", 8.8F, FontStyle.Bold);
            BackColor = Color.Transparent;
            ForeColor = accent;
            AccessibleRole = AccessibleRole.StaticText;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                ControlStyles.SupportsTransparentBackColor, true);
        }

        internal void SetState(string value)
        {
            state = value ?? "";
            switch (state) {
                case "ready":
                    accent = Color.FromArgb(29, 134, 97); tint = Color.FromArgb(231, 246, 238); rim = Color.FromArgb(203, 235, 221); break;
                case "error":
                    accent = Color.FromArgb(187, 80, 71); tint = Color.FromArgb(252, 236, 233); rim = Color.FromArgb(245, 212, 207); break;
                case "checking":
                    accent = Color.FromArgb(53, 104, 203); tint = Color.FromArgb(233, 241, 253); rim = Color.FromArgb(207, 224, 251); break;
                case "stopped":
                    accent = Color.FromArgb(104, 118, 136); tint = Color.FromArgb(237, 242, 246); rim = Color.FromArgb(220, 229, 238); break;
                default:
                    accent = Color.FromArgb(150, 106, 35); tint = Color.FromArgb(255, 244, 221); rim = Color.FromArgb(241, 223, 186); break;
            }
            ForeColor = accent;
            Invalidate();
        }

        protected override void OnPaintBackground(PaintEventArgs e) { }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Parent != null ? Parent.BackColor : Color.White);
            if (Width <= 0 || Height <= 0) return;
            float scale = g.DpiX / 96F;
            float border = Math.Max(1F, scale);
            var box = new RectangleF(border / 2F, border / 2F,
                Math.Max(0F, Width - border), Math.Max(0F, Height - border));
            if (box.Width <= 0F || box.Height <= 0F) return;
            using (var path = RoundedPath(box, Math.Min(box.Height / 2F, 11F * scale)))
            using (var fill = new SolidBrush(tint))
            using (var pen = new Pen(rim, border)) {
                g.FillPath(fill, path);
                g.DrawPath(pen, path);
            }
            float dot = 6F * scale;
            float dotX = 8F * scale;
            float dotY = (Height - dot) / 2F;
            using (var dotBrush = new SolidBrush(accent)) g.FillEllipse(dotBrush, dotX, dotY, dot, dot);
            int left = (int)Math.Round(20F * scale);
            int right = (int)Math.Round(8F * scale);
            var textRect = new Rectangle(left, 0, Math.Max(0, Width - left - right), Height);
            TextRenderer.DrawText(g, Text, Font, textRect, accent,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix |
                TextFormatFlags.EndEllipsis);
        }
    }

    private sealed class NoticeLabel : Label
    {
        private Color tint = Color.FromArgb(255, 247, 232);
        private Color rim = Color.FromArgb(240, 222, 188);
        private Color accent = Color.FromArgb(139, 96, 35);

        internal NoticeLabel()
        {
            AutoSize = true;
            UseMnemonic = false;
            DoubleBuffered = true;
            ResizeRedraw = true;
            Padding = new Padding(12, 9, 12, 9);
            BackColor = Color.Transparent;
            ForeColor = accent;
            AccessibleRole = AccessibleRole.StaticText;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                ControlStyles.SupportsTransparentBackColor, true);
        }

        internal void SetTone(string tone)
        {
            if (tone == "error") {
                tint = Color.FromArgb(253, 237, 234);
                rim = Color.FromArgb(243, 210, 205);
                accent = Color.FromArgb(169, 72, 64);
            } else {
                tint = Color.FromArgb(255, 247, 232);
                rim = Color.FromArgb(240, 222, 188);
                accent = Color.FromArgb(139, 96, 35);
            }
            ForeColor = accent;
            Invalidate();
        }

        protected override void OnPaintBackground(PaintEventArgs e) { }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Parent != null ? Parent.BackColor : PageBack);
            if (Width <= 0 || Height <= 0) return;
            float scale = g.DpiX / 96F;
            float border = Math.Max(1F, scale);
            var box = new RectangleF(border / 2F, border / 2F,
                Math.Max(0F, Width - border), Math.Max(0F, Height - border));
            if (box.Width <= 0F || box.Height <= 0F) return;
            using (var path = RoundedPath(box, 10F * scale))
            using (var fill = new SolidBrush(tint))
            using (var pen = new Pen(rim, border)) {
                g.FillPath(fill, path);
                g.DrawPath(pen, path);
            }
            var textRect = new Rectangle(Padding.Left, Padding.Top,
                Math.Max(0, Width - Padding.Horizontal), Math.Max(0, Height - Padding.Vertical));
            TextRenderer.DrawText(g, Text, Font, textRect, accent,
                TextFormatFlags.WordBreak | TextFormatFlags.Left | TextFormatFlags.Top |
                TextFormatFlags.NoPrefix);
        }
    }

    private sealed class SlimProgressBar : ProgressBar
    {
        private readonly Timer animation;
        private int phase;

        internal SlimProgressBar()
        {
            Style = ProgressBarStyle.Marquee;
            MarqueeAnimationSpeed = 35;
            TabStop = false;
            AccessibleRole = AccessibleRole.ProgressBar;
            AccessibleName = "操作进度";
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            animation = new Timer { Interval = 55 };
            animation.Tick += delegate {
                if (!Visible) return;
                phase = (phase + 1) % 60;
                Invalidate();
            };
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (animation != null) {
                animation.Enabled = Visible;
                if (Visible) Invalidate();
            }
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            e.Graphics.Clear(Parent != null ? Parent.BackColor : PageBack);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Parent != null ? Parent.BackColor : PageBack);
            if (Width <= 0 || Height <= 0) return;
            float scale = g.DpiX / 96F;
            using (var trackPath = RoundedPath(new RectangleF(0F, 0F, Width, Height), Height / 2F))
            using (var track = new SolidBrush(Color.FromArgb(211, 226, 249)))
                g.FillPath(track, trackPath);
            if (!Enabled) return;
            float segment = Math.Max(36F * scale, Width * 0.24F);
            float travel = Width + segment;
            float start = (phase / 60F) * travel - segment;
            using (var clipPath = RoundedPath(new RectangleF(0F, 0F, Width, Height), Height / 2F))
            using (var brush = new SolidBrush(AccentBlue)) {
                GraphicsState saved = g.Save();
                g.SetClip(clipPath, CombineMode.Intersect);
                using (var bar = RoundedPath(new RectangleF(start, 0F, segment, Height), Height / 2F))
                    g.FillPath(brush, bar);
                g.Restore(saved);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && animation != null) {
                animation.Stop();
                animation.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    private sealed class SwitchCheckBox : CheckBox
    {
        private readonly string description;
        private Font descriptionFont;
        private bool hovered;

        internal SwitchCheckBox(string title, string description)
        {
            this.description = description ?? "";
            Text = title ?? "";
            UseMnemonic = false;
            Appearance = Appearance.Normal;
            AutoSize = false;
            Height = 46;
            MinimumSize = new Size(0, 46);
            Dock = DockStyle.Top;
            Font = new Font("Microsoft YaHei UI", 9.75F);
            ForeColor = TextPrimary;
            BackColor = Color.White;
            AccessibleDescription = this.description;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                ControlStyles.SupportsTransparentBackColor, true);
        }

        protected override void OnFontChanged(EventArgs e)
        {
            base.OnFontChanged(e);
            if (descriptionFont != null) descriptionFont.Dispose();
            descriptionFont = new Font(Font.FontFamily, Math.Max(6.5F, Font.SizeInPoints - 1.5F));
            Invalidate();
        }

        protected override void OnMouseEnter(EventArgs e) { hovered = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hovered = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnEnabledChanged(EventArgs e) { if (!Enabled) hovered = false; Invalidate(); base.OnEnabledChanged(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnCheckedChanged(EventArgs e) { Invalidate(); base.OnCheckedChanged(e); }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            e.Graphics.Clear(Parent != null ? Parent.BackColor : Color.White);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Parent != null ? Parent.BackColor : Color.White);
            if (Width <= 0 || Height <= 0) return;
            float scale = Height / 46F;
            if (scale <= 0F) scale = 1F;
            if (hovered && Enabled) {
                using (var path = RoundedPath(new RectangleF(0F, scale, Width - 1F, Height - 2F * scale), 9F * scale))
                using (var fill = new SolidBrush(Color.FromArgb(246, 249, 253)))
                    g.FillPath(fill, path);
            }
            using (var line = new Pen(Divider, Math.Max(1F, scale)))
                g.DrawLine(line, 2F * scale, Height - 0.5F * scale, Width - 2F * scale, Height - 0.5F * scale);

            float switchWidth = 42F * scale;
            float switchHeight = 24F * scale;
            float rightPad = 8F * scale;
            var trackRect = new RectangleF(Width - rightPad - switchWidth, (Height - switchHeight) / 2F,
                switchWidth, switchHeight);
            Color track = !Enabled
                ? (Checked ? Color.FromArgb(183, 202, 233) : Color.FromArgb(226, 232, 240))
                : Checked ? AccentBlue : Color.FromArgb(203, 213, 225);
            using (var path = RoundedPath(trackRect, switchHeight / 2F))
            using (var brush = new SolidBrush(track)) g.FillPath(brush, path);
            float inset = 2.5F * scale;
            float thumb = switchHeight - inset * 2F;
            float thumbX = Checked ? trackRect.Right - inset - thumb : trackRect.Left + inset;
            float thumbY = trackRect.Top + inset;
            using (var thumbBrush = new SolidBrush(Enabled ? Color.White : Color.FromArgb(248, 250, 252)))
            using (var thumbPen = new Pen(Color.FromArgb(206, 216, 229), Math.Max(1F, scale))) {
                g.FillEllipse(thumbBrush, thumbX, thumbY, thumb, thumb);
                g.DrawEllipse(thumbPen, thumbX, thumbY, thumb, thumb);
            }

            int textLeft = (int)Math.Round(4F * scale);
            int textWidth = Math.Max(0, Width - textLeft -
                (int)Math.Round(switchWidth + rightPad + 10F * scale));
            var titleRect = new Rectangle(textLeft, (int)Math.Round(6F * scale),
                textWidth, (int)Math.Round(21F * scale));
            TextRenderer.DrawText(g, Text, Font, titleRect,
                Enabled ? TextPrimary : Color.FromArgb(122, 136, 152),
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix |
                TextFormatFlags.EndEllipsis);
            Font detailFont = descriptionFont ?? Font;
            var descriptionRect = new Rectangle(textLeft, (int)Math.Round(25F * scale),
                textWidth, (int)Math.Round(17F * scale));
            TextRenderer.DrawText(g, description, detailFont, descriptionRect,
                Enabled ? TextSecondary : Color.FromArgb(146, 158, 172),
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix |
                TextFormatFlags.EndEllipsis);
            if (Focused && ShowFocusCues) {
                Color back = Parent != null ? Parent.BackColor : Color.White;
                ControlPaint.DrawFocusRectangle(g, Rectangle.Inflate(ClientRectangle, -3, -3), TextPrimary, back);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && descriptionFont != null) {
                descriptionFont.Dispose();
                descriptionFont = null;
            }
            base.Dispose(disposing);
        }
    }

    private sealed class RoundedButton : Button
    {
        private readonly Color normalColor;
        private readonly Color hoverColor;
        private readonly Color borderColor;
        private readonly Color textColor;
        private bool hovered;
        private bool pressed;

        internal RoundedButton(Color normalColor, Color hoverColor, Color borderColor, Color textColor)
        {
            this.normalColor = normalColor;
            this.hoverColor = hoverColor;
            this.borderColor = borderColor;
            this.textColor = textColor;
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            UseMnemonic = false;
            DoubleBuffered = true;
            ForeColor = textColor;
            BackColor = normalColor;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        protected override void OnMouseEnter(EventArgs e) { if (Enabled) { hovered = true; Invalidate(); } base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hovered = false; pressed = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left) { pressed = true; Invalidate(); }
            base.OnMouseDown(e);
        }
        protected override void OnMouseUp(MouseEventArgs e) { pressed = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnMouseCaptureChanged(EventArgs e) { pressed = false; Invalidate(); base.OnMouseCaptureChanged(e); }
        protected override void OnEnabledChanged(EventArgs e) { if (!Enabled) { hovered = false; pressed = false; } Invalidate(); base.OnEnabledChanged(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }
        protected override void OnFontChanged(EventArgs e) { Invalidate(); base.OnFontChanged(e); }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            e.Graphics.Clear(Parent != null ? Parent.BackColor : PageBack);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Parent != null ? Parent.BackColor : PageBack);
            if (Width <= 0 || Height <= 0) return;
            float scale = g.DpiX / 96F;
            float border = Math.Max(1F, scale);
            var box = new RectangleF(border / 2F, border / 2F,
                Math.Max(0F, Width - border), Math.Max(0F, Height - border));
            if (box.Width <= 0F || box.Height <= 0F) return;
            Color fill = !Enabled ? Mix(normalColor, PageBack, 0.64F)
                : pressed ? ControlPaint.Dark(hoverColor, 0.06F) : hovered ? hoverColor : normalColor;
            Color rim = !Enabled ? Mix(borderColor, CardBorder, 0.5F) : borderColor;
            Color foreground = Enabled ? textColor : Color.FromArgb(108, 130, 158);
            using (var path = RoundedPath(box, 11F * scale))
            using (var brush = new SolidBrush(fill))
            using (var pen = new Pen(rim, border)) {
                g.FillPath(brush, path);
                g.DrawPath(pen, path);
            }
            TextRenderer.DrawText(g, Text, Font, ClientRectangle, foreground,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            if (Focused && ShowFocusCues && Enabled) {
                ControlPaint.DrawFocusRectangle(g, Rectangle.Inflate(ClientRectangle, -5, -5), foreground, fill);
            }
        }
    }

    internal void BeginOperation(string action, DateTimeOffset started)
    {
        operationStart = started;
        working = true;
        currentPhase = "checking";
        SetHeadline("正在检查连接", "checking");
        summaryText = LinkStatusPresentation.PhaseDescription("checking");
        SetStatus(desktopStatus, "检查中", "checking");
        ShowNotice("");
        activity.Visible = true;
        SetBusy(true);
        UpdateElapsed();
    }

    internal void UpdateProgress(Dictionary<string, object> operation)
    {
        currentPhase = LinkStatusPresentation.Text(operation, "phase");
        // A worker completion is a receipt. Only the complete current checks
        // in ApplySnapshot may produce a successful headline.
        bool needsReadback = currentPhase == "ready";
        if (needsReadback) currentPhase = "verifying";
        SetHeadline(LinkStatusPresentation.PhaseTitle(currentPhase), currentPhase);
        // Only fixed presentation text is rendered from the operation phase;
        // subprocess output and arbitrary persisted messages never reach UI.
        summaryText = LinkStatusPresentation.PhaseDescription(currentPhase);
        working = needsReadback || LinkStatusPresentation.Flag(operation, "active");
        activity.Visible = working;
        SetBusy(working);
        SetStatus(desktopStatus, working ? "处理中" : "待确认", working ? "checking" : "unknown");
        ShowNotice(currentPhase == "restarting_desktop" ? "Codex 正在重启，会话将短暂中断。" : "");
        DateTimeOffset start;
        if (LinkStatusPresentation.TryTime(operation, "startedAt", out start)) operationStart = start;
        UpdateElapsed();
        if (!working) timing.Text = "完成时间 " + LinkStatusPresentation.LocalTime(operation,
            LinkStatusPresentation.Text(operation, "completedAt").Length > 0 ? "completedAt" : "updatedAt");
    }

    internal void UpdateElapsed()
    {
        if (working) timing.Text = "已用时 " + Math.Max(0, (int)(DateTimeOffset.UtcNow - operationStart).TotalSeconds)
            + " 秒 · " + LinkStatusPresentation.PhaseTitle(currentPhase);
    }

    internal void SetBusy(bool busy)
    {
        primary.Enabled = !busy;
        refresh.Enabled = !busy;
    }

    internal void ApplyGuardian(Dictionary<string, object> guardian, bool busy, string error)
    {
        applying = true;
        try {
            bool hasError = !String.IsNullOrEmpty(error);
            guardianEnabled.Checked = LinkStatusPresentation.Flag(guardian, "enabled");
            allowRestart.Checked = LinkStatusPresentation.Flag(guardian, "allowForceRestart");
            guardianEnabled.Enabled = guardian != null && !busy && !hasError;
            allowRestart.Enabled = LinkStatusPresentation.HasRestartPolicy(guardian) && !busy && !hasError;
            policy.Text = hasError ? error : LinkStatusPresentation.GuardianPolicy(guardian);
            policy.Visible = hasError || !LinkStatusPresentation.HasRestartPolicy(guardian) || allowRestart.Checked;
        } finally { applying = false; }
    }

    internal void ApplySnapshot(Dictionary<string, object> snapshot, string summary, bool busy, string detailText)
    {
        if (snapshot == null) return;
        working = busy;
        object value;
        var paused = LinkStatusPresentation.Flag(snapshot, "paused");
        var startup = snapshot.TryGetValue("startupOutcome", out value) ? value as Dictionary<string, object> : null;
        var state = LinkStatusPresentation.Text(startup, "state");
        if (paused) currentPhase = "stopped";
        else if (state == "pending") { currentPhase = "pending"; working = true; }
        else if (state == "failed" || state == "blocked") currentPhase = "failed";
        else if (state == "partial") currentPhase = "partial";
        else currentPhase = LinkStatusPresentation.CoreReady(snapshot) ? "ready" : "partial";
        SetHeadline(working ? LinkStatusPresentation.PhaseTitle(currentPhase) : "连接状态", currentPhase);
        summaryText = summary ?? "";
        activity.Visible = working;
        var diagnostics = snapshot.TryGetValue("diagnostics", out value) ? value as Dictionary<string, object> : null;
        var stampSource = !paused && diagnostics != null && diagnostics.ContainsKey("checkedAt") ? diagnostics : snapshot;
        timing.Text = (paused ? "上次检查 " : "检查时间 ") + LinkStatusPresentation.LocalTime(stampSource, "checkedAt");
        var ready = LinkStatusPresentation.DesktopReady(snapshot) && currentPhase != "failed";
        SetStatus(desktopStatus, paused ? "已停止" : working ? "处理中" : ready ? "已就绪" : "需要检查",
            paused ? "stopped" : working ? "checking" : ready ? "ready" : "error");
        var phoneRecent = LinkStatusPresentation.CheckState(snapshot, "phone_recent") == "ready";
        var publicState = LinkStatusPresentation.CheckState(snapshot, "public");
        var publicFailed = publicState == "error" || publicState == "blocked";
        SetStatus(phoneStatus, paused ? "未连接" : publicFailed ? "入口异常" : phoneRecent ? "前台已核验" : "前台待核验",
            paused ? "stopped" : publicFailed ? "error" : phoneRecent ? "ready" : "unknown");
        ShowNotice(working ? "" : LinkStatusPresentation.CompactIssue(snapshot));
        var verifyAccount = LinkStatusPresentation.OnlySecurityVerification(snapshot);
        primary.Text = paused ? "启动连接" : working ? "处理中…" : verifyAccount ? "重新检查" : "修复连接";
        primary.Tag = paused ? "Start" : verifyAccount ? "Status" : "Repair";
        hints.SetToolTip(primary, paused ? "启动手机链路，保留当前 Codex 进程。" : verifyAccount ? "重新检查安全验证结果；不会重启 Codex。" : "检查并修复连接；必要时可能重启 Codex。");
        fullDiagnosticText = detailText ?? "";
        sessionSummary.Text = "会话读取：" + (paused ? "未检查" : LinkStatusPresentation.CheckState(snapshot, "sessions") == "ready"
            ? "已通过 · 发送未验证" : "待确认");
        var recovery = snapshot.TryGetValue("restartRecovery", out value) ? value as Dictionary<string, object> : null;
        recoverySummary.Text = LinkStatusPresentation.Text(recovery, "message");
        recoverySummary.Visible = recoverySummary.Text.Length > 0;
        SetBusy(working);
    }

    internal void ShowFailure(string message)
    {
        working = false;
        currentPhase = "failed";
        SetHeadline(LinkStatusPresentation.PhaseTitle("failed"), "failed");
        summaryText = message ?? "";
        SetStatus(desktopStatus, "需要检查", "error");
        ShowNotice(summaryText, "error");
        timing.Text = "检查时间 " + DateTimeOffset.Now.ToString("MM-dd HH:mm:ss");
        activity.Visible = false;
        SetBusy(false);
    }

    internal void BeginExitStop()
    {
        operationStart = DateTimeOffset.UtcNow;
        working = true;
        currentPhase = "stopped";
        SetHeadline("正在停止链路", "checking");
        summaryText = "等待本应用的后台组件停止后退出；Codex 会保留。";
        SetStatus(desktopStatus, "正在停止", "checking");
        ShowNotice("");
        activity.Visible = true;
        SetBusy(true);
        guardianEnabled.Enabled = false;
        allowRestart.Enabled = false;
        timing.Text = "正在等待停止完成";
    }

    internal void ShowExitStopFailure(string message)
    {
        ShowFailure(message);
        SetHeadline("停止未完成，尚未退出", "failed");
        primary.Text = "重试停止并退出";
        primary.Tag = "Stop";
        refresh.Enabled = false;
        guardianEnabled.Enabled = false;
        allowRestart.Enabled = false;
    }

    internal void Shutdown()
    {
        disposing = true;
        Close();
        Dispose();
    }
}

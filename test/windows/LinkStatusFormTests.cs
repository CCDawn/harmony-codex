using System;
using System.Collections.Generic;
using System.Reflection;
using System.Windows.Forms;

internal static class LinkStatusFormTests
{
    private static int count;
    private static void Check(bool value, string name) { if (!value) { Console.Error.WriteLine("FAIL " + name); throw new Exception(name); } count++; }
    private static T Field<T>(object value, string name) { return (T)value.GetType().GetField(name, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(value); }
    private static object Call(object value, string name, params object[] args) { return value.GetType().GetMethod(name, BindingFlags.NonPublic | BindingFlags.Instance).Invoke(value, args); }
    private static int ScrollSurfaceCount(Control root)
    {
        int result = root is DataGridView || root is TextBox && ((TextBox)root).ScrollBars != ScrollBars.None
            || root is ScrollableControl && ((ScrollableControl)root).AutoScroll ? 1 : 0;
        foreach (Control child in root.Controls) result += ScrollSurfaceCount(child);
        return result;
    }
    private static Dictionary<string, object> CheckRow(string id, string state)
    { return new Dictionary<string, object> { { "id", id }, { "title", id }, { "state", state }, { "message", "检测结果" } }; }
    private static Dictionary<string, object> Snapshot()
    {
        return new Dictionary<string, object> { { "bridgeHealthy", true }, { "desktopLive", true }, { "paused", false },
            { "checkedAt", DateTimeOffset.UtcNow.ToString("o") }, { "diagnostics", new Dictionary<string, object> {
                { "checks", new object[] { CheckRow("bridge", "ready"), CheckRow("desktop", "ready"), CheckRow("sessions", "ready"),
                    CheckRow("companion", "ready"), CheckRow("public", "error"), CheckRow("phone_recent", "waiting"), CheckRow("phone_debug", "waiting") } } } } };
    }
    private static Dictionary<string, object> Operation(DateTimeOffset now)
    {
        return new Dictionary<string, object> { { "version", 1 }, { "operationId", Guid.NewGuid().ToString("N") },
            { "action", "Repair" }, { "phase", "restarting_desktop" }, { "active", true },
            { "startedAt", now.AddSeconds(-10).ToString("o") }, { "updatedAt", now.ToString("o") },
            { "deadlineAt", now.AddMinutes(7).ToString("o") } };
    }
    [STAThread]
    private static void Main(string[] args)
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        var now = DateTimeOffset.UtcNow;
        Check(LinkStatusPresentation.GuardianPolicy(null).Contains("尚未读取"), "missing permission cannot claim restart is allowed");
        var policy = new Dictionary<string, object> { { "enabled", true }, { "allowForceRestart", false } };
        Check(LinkStatusPresentation.GuardianPolicy(policy).Contains("不会自动重启"), "denied permission is explicit");
        var op = Operation(now);
        Check(LinkStatusPresentation.AcceptOperation(op, "Repair", now, "", now), "join an existing live operation");
        Check(!LinkStatusPresentation.AcceptOperation(op, "Start", now, "", now), "different action cannot replace progress");
        op["active"] = false; op["updatedAt"] = now.AddSeconds(-1).ToString("o");
        Check(!LinkStatusPresentation.AcceptOperation(op, "Repair", now, "", now), "old completion cannot satisfy a new click");
        op = Operation(now); op["deadlineAt"] = now.AddSeconds(-1).ToString("o");
        Check(!LinkStatusPresentation.AcceptOperation(op, "Repair", now, "", now), "expired operation cannot remain live");
        op = Operation(now); op["updatedAt"] = now.AddMinutes(1).ToString("o");
        Check(!LinkStatusPresentation.AcceptOperation(op, "Repair", now, "", now), "future progress is rejected");
        var snapshot = Snapshot();
        var currentOperation = Operation(now);
        snapshot["checkedAt"] = now.AddSeconds(-30).ToString("o");
        Check(!LinkStatusPresentation.IsFreshReadback(snapshot, currentOperation, now, now), "previous healthy snapshot cannot confirm current repair");
        snapshot["checkedAt"] = now.ToString("o");
        Check(LinkStatusPresentation.IsFreshReadback(snapshot, currentOperation, now, now), "current complete readback can confirm repair");
        Check(LinkStatusPresentation.CoreReady(snapshot), "desktop readiness is independent of public/phone status");
        var rows = (object[])((Dictionary<string, object>)snapshot["diagnostics"])["checks"];
        ((Dictionary<string, object>)rows[2])["state"] = "error";
        Check(!LinkStatusPresentation.CoreReady(snapshot), "failed conversation read cannot claim desktop is ready");
        ((Dictionary<string, object>)rows[2])["state"] = "ready";
        int changes = 0;
        using (var form = new LinkStatusForm(delegate(string action) { }, delegate(bool enabled) { changes++; }, delegate(bool allowed) { changes++; })) {
            Check(form.MinimumSize.Width >= 460, "native auto sizing cannot shrink the form below its content width");
            form.ApplyGuardian(policy, false, "");
            Check(changes == 0, "hydrating confirmed policy cannot submit changes");
            Check(!Field<CheckBox>(form, "allowRestart").Checked, "UI reflects denied restart permission");
            Check(Field<CheckBox>(form, "allowRestart").Enabled, "confirmed policy is editable");
            form.ApplyGuardian(null, false, "");
            Check(!Field<CheckBox>(form, "allowRestart").Enabled, "unknown policy stays disabled");
            form.BeginOperation("Start", now);
            Check(Field<Label>(form, "headline").Text.Contains("检查"), "startup has immediate status");
            Check(!Field<Button>(form, "primary").Enabled, "running operation prevents duplicate UI clicks");
            form.UpdateProgress(Operation(now));
            Check(Field<Label>(form, "headline").Text.Contains("重启"), "actual restart phase is visible");
            Check(!Field<Button>(form, "primary").Enabled, "shared active operation disables repeated repair requests");
            var resuming = Operation(now); resuming["phase"] = "resuming_sessions";
            Check(LinkStatusPresentation.AcceptOperation(resuming, "Repair", now, "", now), "session recovery progress is accepted for the current repair");
            form.UpdateProgress(resuming);
            Check(Field<Label>(form, "headline").Text.Contains("恢复被中断"), "session recovery has its own visible phase");
            Check(!Field<Button>(form, "primary").Enabled, "session recovery does not enable duplicate restart requests");
            form.ApplySnapshot(snapshot, "桌面读取通过，公网仍未通过", false, "详细信息");
            Check(ScrollSurfaceCount(form) == 0, "main connection window contains no nested scrolling surface");
            Check(Field<Label>(form, "headline").Text == "连接状态", "compact title avoids repeating row status");
            Check(Field<Label>(form, "desktopStatus").Text.Contains("已就绪"), "desktop row describes only verified desktop scope");
            Check(Field<Label>(form, "phoneStatus").Text.Contains("入口异常"), "public failure cannot be hidden by a ready desktop");
            Check(Field<Label>(form, "notice").Text.Contains("公网入口不可用"), "actionable public failure remains on the collapsed surface");
            Check(Field<string>(form, "summaryText").Contains("公网仍未通过"), "full readback summary remains available in the separate diagnostic viewer");
            Check(!Field<bool>(form, "advancedExpanded"), "permissions and diagnostic details are collapsed by default");
            Call(form, "ToggleAdvanced");
            Check(Field<bool>(form, "advancedExpanded"), "diagnostics can be expanded without a backend operation");
            Check(Field<Panel>(form, "advanced").Contains(Field<CheckBox>(form, "guardianEnabled")), "recovery settings stay available inside expanded diagnostics");
            Check(ScrollSurfaceCount(form) == 0, "expanded settings retain no table, text box or container scrollbar");
            Call(form, "ToggleAdvanced");
            Check(!Field<bool>(form, "advancedExpanded") && changes == 0, "collapsing settings cannot submit policy changes");
            ((Dictionary<string, object>)rows[4])["state"] = "ready";
            form.ApplySnapshot(snapshot, "", false, "");
            Check(Field<Label>(form, "phoneStatus").Text.Contains("前台待核验"), "public reachability does not confirm a foreground phone check");
            Check(Field<Label>(form, "notice").Text == "", "healthy desktop and unverified phone do not show redundant advice");
            ((Dictionary<string, object>)rows[5])["state"] = "ready";
            form.ApplySnapshot(snapshot, "", false, "");
            var phoneStatus = Field<Label>(form, "phoneStatus");
            Check(phoneStatus.Text.Contains("前台已核验"), "recent phone poll confirms only a foreground check");
            var phoneHint = Field<ToolTip>(form, "hints").GetToolTip(phoneStatus);
            Check(phoneHint.Contains("前台核验") && phoneHint.Contains("后台存活"), "phone hint explains the foreground check boundary");
            form.PerformLayout(); phoneStatus.Parent.PerformLayout();
            Check(phoneStatus.Left >= phoneStatus.Parent.Controls[1].Right && phoneStatus.Right <= phoneStatus.Parent.ClientSize.Width,
                "foreground badge fits the existing phone row without overlapping its title");
            var refresh = Field<Button>(form, "refresh");
            var primary = Field<Button>(form, "primary");
            Check(refresh.Height == primary.Height, "footer actions share a common height");
            using (var graphics = form.CreateGraphics()) {
                var scale = graphics.DpiX / 96F;
                Check(phoneStatus.Padding.Horizontal >= (int)(27 * scale), "badge reserves space for its scaled dot and inset");
                Check(Field<CheckBox>(form, "allowRestart").Height >= (int)(42 * scale), "both lines of restart policy fit at system DPI");
            }
            var companion = (Dictionary<string, object>)rows[3];
            companion["state"] = "error"; companion["failureReason"] = "security_verification_required";
            form.ApplySnapshot(snapshot, "个人助手需要安全验证", false, "");
            Check(!LinkStatusPresentation.CoreReady(snapshot), "a personal assistant challenge cannot pass the aggregate check");
            Check(Field<Label>(form, "desktopStatus").Text.Contains("已就绪"), "a challenge does not invent an outage of the verified normal conversation channel");
            Check(Field<Label>(form, "notice").Text.Contains("个人助手需要安全验证"), "the main window identifies the actual failed channel and action");
            Check((string)Field<Button>(form, "primary").Tag == "Status" && Field<Button>(form, "primary").Text == "重新检查", "security verification offers read-only recheck instead of a desktop restart");
            Check(ScrollSurfaceCount(form) == 0, "verification notice preserves the compact window without scrollbars");
            ((Dictionary<string, object>)rows[4])["state"] = "error";
            form.ApplySnapshot(snapshot, "", false, "");
            Check((string)Field<Button>(form, "primary").Tag == "Repair", "a concurrent public fault retains the real repair action");
            ((Dictionary<string, object>)rows[4])["state"] = "ready";
            companion["state"] = "ready"; companion.Remove("failureReason");
            form.ApplySnapshot(snapshot, "", false, "");
            Check((string)Field<Button>(form, "primary").Tag == "Repair", "normal lifecycle action returns after the challenge is resolved");
            snapshot["paused"] = true;
            form.ApplySnapshot(snapshot, "", false, "");
            Check(Field<Label>(form, "desktopStatus").Text.Contains("已停止"), "stopped link cannot retain an old ready badge");
            Check((string)Field<Button>(form, "primary").Tag == "Start" && Field<Button>(form, "primary").Text == "启动连接", "stopped primary action still starts the existing lifecycle");
            snapshot["paused"] = false;
            ((Dictionary<string, object>)rows[2])["state"] = "error";
            form.ApplySnapshot(snapshot, "会话读取失败", false, "");
            Check(!Field<Label>(form, "desktopStatus").Text.Contains("已就绪"), "unreadable sessions cannot produce a successful desktop badge");
            Check(Field<Label>(form, "notice").Text.Contains("无法读取会话"), "conversation failure remains visible without expanding diagnostics");
            var receipt = Operation(now); receipt["phase"] = "ready"; receipt["active"] = false;
            form.UpdateProgress(receipt);
            Check(!Field<Label>(form, "headline").Text.Contains("已就绪"), "terminal receipt cannot override failed current checks");
            Check(Field<Label>(form, "headline").Text.Contains("验证"), "completion waits for independent readback");
            form.ShowFailure("本机资源不足，操作未完成");
            Check(!Field<ProgressBar>(form, "activity").Visible, "failed operation stops progress animation");
            form.BeginExitStop();
            Check(Field<Label>(form, "headline").Text.Contains("正在停止"), "exit waits visibly for Stop");
            Check(!Field<Button>(form, "primary").Enabled && !Field<Button>(form, "refresh").Enabled, "stopping prevents competing actions");
            Check(!Field<CheckBox>(form, "guardianEnabled").Enabled, "exit prevents re-enabling guardian");
            form.ShowExitStopFailure("fixture timeout");
            Check(!form.IsDisposed, "failed Stop keeps the form alive");
            Check(Field<Button>(form, "primary").Enabled && (string)Field<Button>(form, "primary").Tag == "Stop", "failed exit retries Stop instead of Start or Repair");
            Check(!Field<Button>(form, "refresh").Enabled, "failed exit cannot replace retry with stale state");
            var close = new FormClosingEventArgs(CloseReason.UserClosing, false);
            typeof(Form).GetMethod("OnFormClosing", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(form, new object[] { close });
            Check(close.Cancel && !form.IsDisposed, "window X hides instead of stopping or disposing the application");
        }
        string selectedAction = null;
        using (var interactionForm = new LinkStatusForm(delegate(string action) { selectedAction = action; }, delegate(bool enabled) { }, delegate(bool allowed) { })) {
            interactionForm.StartPosition = FormStartPosition.Manual;
            interactionForm.Location = new System.Drawing.Point(-12000, -12000);
            interactionForm.ShowInTaskbar = false;
            interactionForm.ApplySnapshot(Snapshot(), "", false, "");
            interactionForm.Show();
            int compactHeight = interactionForm.Height;
            Call(interactionForm, "ToggleAdvanced");
            Check(interactionForm.Height > compactHeight, "expanded view grows to show settings");
            Call(interactionForm, "ToggleAdvanced");
            Check(interactionForm.Visible && interactionForm.Height == compactHeight, "collapse restores compact window");
            Field<Button>(interactionForm, "refresh").PerformClick();
            Check(selectedAction == "Status", "refresh requests read-only status");
        }
        Console.WriteLine("PASS " + count + " desktop status behavior checks");
        if (args.Length > 0 && args[0] == "--show") {
            var form = new LinkStatusForm(delegate(string action) { }, delegate(bool enabled) { }, delegate(bool allowed) { });
            form.Text = "Codex 手机链路 · 预览验收";
            form.ApplyGuardian(policy, false, "");
            form.ApplySnapshot(Snapshot(), "桌面连接与会话读取正常；手机最近未报告在线。", false,
                "这里只展示固定测试数据，不连接真实服务、不启动通话。\r\n手机安装调试：未连接。此状态不代表手机会话是否在线。");
            Application.Run(form);
        }
    }
}

using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

internal static class Program
{
    internal static readonly JavaScriptSerializer Json = new JavaScriptSerializer();

    [STAThread]
    private static void Main(string[] args)
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        try
        {
            if (args.Length == 1 && args[0] == "--track")
            {
                bool created;
                using (var gate = new Mutex(false, Product.TrackerMutex, out created))
                {
                    if (!created) return;
                    var config = ReadInstallation();
                    if (config == null) throw new InvalidOperationException("請先完成 Steam 設定。");
                    using (var tracker = new Tracker(config)) Application.Run(tracker);
                }
                return;
            }

            bool managerCreated;
            using (var gate = new Mutex(false, @"Local\NightreignSteamStatusAppSetup", out managerCreated))
            {
                if (!managerCreated)
                {
                    MessageBox.Show("設定視窗已開啟。", Product.Caption);
                    return;
                }
                Application.Run(new SetupWindow());
            }
        }
        catch (Exception error)
        {
            Product.LogError(error);
            MessageBox.Show(error.Message, Product.Caption, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    internal static Installation ReadInstallation()
    {
        var result = ReadStoredInstallation();
        return result != null && result.IsValid() ? result : null;
    }

    internal static Installation ReadStoredInstallation()
    {
        if (!File.Exists(Product.ManifestFile)) return null;
        var result = Json.Deserialize<Installation>(File.ReadAllText(Product.ManifestFile, Disk.Utf8));
        return result != null && result.Account != 0 ? result : null;
    }

    internal static bool TrackerRunning()
    {
        Mutex gate;
        if (!Mutex.TryOpenExisting(Product.TrackerMutex, out gate)) return false;
        gate.Dispose();
        return true;
    }

    internal static void RequestTrackerStop()
    {
        if (!TrackerRunning()) return;
        EventWaitHandle stop;
        if (EventWaitHandle.TryOpenExisting(Product.TrackerStopEvent, out stop))
        {
            using (stop) stop.Set();
            return;
        }

        // v1.2.0 and earlier have no stop event. Only stop our installed background executable.
        bool stoppedLegacyTracker = false;
        int ownPid;
        using (var self = Process.GetCurrentProcess()) ownPid = self.Id;
        foreach (var process in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(Product.InstalledApp)))
        {
            using (process)
            {
                if (process.Id == ownPid || process.MainWindowHandle != IntPtr.Zero) continue;
                try
                {
                    if (!process.HasExited && String.Equals(process.MainModule.FileName, Product.InstalledApp,
                        StringComparison.OrdinalIgnoreCase))
                    {
                        process.Kill();
                        stoppedLegacyTracker = true;
                    }
                }
                catch (InvalidOperationException) { }
                catch (System.ComponentModel.Win32Exception) { }
            }
        }
        if (stoppedLegacyTracker && File.Exists(Product.Marker))
            File.WriteAllText(Product.Marker, "", Disk.Utf8);
    }

    internal static void PreparePayload()
    {
        Directory.CreateDirectory(Product.Home);
        Directory.CreateDirectory(Product.PhaseFolder);
        string running = Application.ExecutablePath;
        if (!String.Equals(running, Product.InstalledApp, StringComparison.OrdinalIgnoreCase))
            WriteIfChanged(Product.InstalledApp, File.ReadAllBytes(running));

        using (var asset = typeof(Program).Assembly.GetManifestResourceStream("PhaseShortcut.exe"))
        {
            if (asset == null) throw new InvalidOperationException("安裝包缺少階段程式。請重新下載。");
            using (var buffer = new MemoryStream())
            {
                asset.CopyTo(buffer);
                byte[] helper = buffer.ToArray();
                foreach (var status in ExpeditionClock.Statuses)
                    WriteIfChanged(Product.ExecutableFor(status.Key), helper);
            }
        }
    }

    private static void WriteIfChanged(string file, byte[] data)
    {
        if (File.Exists(file) && File.ReadAllBytes(file).SequenceEqual(data)) return;
        Disk.Replace(file, data);
    }
}

internal sealed class SetupWindow : Form
{
    private readonly Label summary;
    private readonly Label steps;
    private readonly Button install;
    private readonly Button start;
    private readonly Button remove;
    private readonly Button cancel;
    private readonly System.Windows.Forms.Timer poll = new System.Windows.Forms.Timer { Interval = 900 };
    private uint pendingAccount;
    private bool pendingRemoval;
    private SteamSession steamToReopen;
    private DateTime removalWaitStarted;
    private bool startWhenSteamReturns;
    private bool automaticStartQueued;
    private string message;

    internal SetupWindow()
    {
        Text = Product.Caption;
        Icon = SystemIcons.Information;
        Font = new Font("Microsoft JhengHei UI", 10F);
        BackColor = Color.FromArgb(23, 31, 42);
        ForeColor = Color.WhiteSmoke;
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(560, 326);
        MinimumSize = new Size(576, 365);
        var layout = new TableLayoutPanel {
            Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 6, Padding = new Padding(24, 20, 24, 16)
        };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 25));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 49));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 47));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
        var title = new Label { Text = Product.Caption, Dock = DockStyle.Fill, Font = new Font(Font.FontFamily, 21F, FontStyle.Bold) };
        layout.Controls.Add(title);
        layout.Controls.Add(new Label { Text = "在 Steam 好友名單顯示本局遠征時間", ForeColor = Color.LightSlateGray, Dock = DockStyle.Fill });
        summary = new Label { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, Font = new Font(Font.FontFamily, 11F, FontStyle.Bold) };
        steps = new Label { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft };
        layout.Controls.Add(summary);
        layout.Controls.Add(steps);
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false };
        install = CreateButton("首次設定／修復", BeginInstall, true, 154);
        start = CreateButton("開始追蹤", StartTracking, false, 111);
        remove = CreateButton("一鍵移除", BeginRemoval, false, 149);
        cancel = CreateButton("取消等待", CancelPending, false, 115);
        buttons.Controls.AddRange(new Control[] { install, start, remove, cancel });
        layout.Controls.Add(buttons);
        layout.Controls.Add(new Label { Text = "v" + Product.Version + "  ·  本機畫面辨識", Dock = DockStyle.Fill, ForeColor = Color.LightSlateGray });
        Controls.Add(layout);

        poll.Tick += (sender, args) => UpdateState();
        FormClosing += (sender, args) => {
            if (WaitingForAutomaticExit()) args.Cancel = true;
        };
        FormClosed += (sender, args) => poll.Dispose();
        UpdateState();
        poll.Start();
    }

    private Button CreateButton(string text, Action action, bool primary, int width)
    {
        var button = new Button {
            Text = text, Width = width, Height = 36, FlatStyle = FlatStyle.Flat, ForeColor = Color.WhiteSmoke,
            BackColor = primary ? Color.FromArgb(38, 101, 185) : Color.FromArgb(43, 58, 75),
            UseVisualStyleBackColor = false
        };
        button.FlatAppearance.BorderSize = 0;
        button.Click += (sender, args) => Execute(action);
        return button;
    }

    private void Execute(Action action)
    {
        try { action(); }
        catch (Exception error)
        {
            Product.LogError(error);
            CancelPending();
            message = error.Message;
        }
        UpdateState(false);
    }

    private void BeginInstall()
    {
        if (Program.TrackerRunning()) throw new InvalidOperationException("請先在系統匣選「結束追蹤」。");
        var steam = SteamSession.Read();
        var installed = Program.ReadStoredInstallation();
        uint account = steam.LoggedIn ? steam.Account : installed == null ? 0 : installed.Account;
        if (account == 0) throw new InvalidOperationException("請先開啟 Steam 並登入要使用的帳號，再按首次設定。");
        if (installed != null && installed.Account != account)
            throw new InvalidOperationException("這台電腦已設定另一個 Steam 帳號。請先移除舊的 Steam 設定。");
        pendingAccount = account;
        pendingRemoval = false;
        message = null;
    }

    private void BeginRemoval()
    {
        var installation = Program.ReadStoredInstallation();
        if (installation == null) return;
        SteamSession.Read().ShortcutFile(installation.Account);
        pendingAccount = installation.Account;
        pendingRemoval = true;
        startWhenSteamReturns = false;
        automaticStartQueued = false;
        removalWaitStarted = DateTime.UtcNow;
        message = null;
        Program.RequestTrackerStop();
    }

    private void CancelPending()
    {
        pendingAccount = 0;
        pendingRemoval = false;
        steamToReopen = null;
        startWhenSteamReturns = false;
        message = null;
    }

    private bool WaitingForAutomaticExit()
    {
        return steamToReopen != null && DateTime.UtcNow - removalWaitStarted < TimeSpan.FromSeconds(30);
    }

    private void AdvanceRemoval(SteamSession steam, bool running, bool tracker, bool gameRunning)
    {
        if (tracker) return;
        if (!running)
        {
            var reopen = steamToReopen;
            steamToReopen = null;
            try { CommitPending(); }
            finally { if (reopen != null) reopen.Reopen(); }
        }
        else if (steamToReopen == null && !gameRunning && steam.LoggedIn && steam.Account == pendingAccount)
        {
            steam.RequestExit();
            steamToReopen = steam;
            removalWaitStarted = DateTime.UtcNow;
        }
    }

    private void CommitPending()
    {
        if (Program.TrackerRunning()) throw new InvalidOperationException("請先在系統匣結束追蹤。");
        var steam = SteamSession.Read();
        string file = steam.ShortcutFile(pendingAccount);
        if (pendingRemoval)
        {
            ShortcutStore.Commit(file, Product.PhaseFolder, pendingAccount, true);
            File.Delete(Product.ManifestFile);

            message = "已移除計時捷徑和隱藏清單項目。";
        }
        else
        {
            Program.PreparePayload();
            var result = ShortcutStore.Commit(file, Product.PhaseFolder, pendingAccount, false);

            Disk.Replace(Product.ManifestFile, Disk.Utf8.GetBytes(Program.Json.Serialize(result)));
            message = null;
            startWhenSteamReturns = true;
        }
        pendingAccount = 0;
        pendingRemoval = false;
    }

    private void StartTracking()
    {
        var installation = Program.ReadInstallation();
        var steam = SteamSession.Read();
        if (installation == null) throw new InvalidOperationException("請先完成首次設定。");
        if (!steam.LoggedIn || steam.Account != installation.Account)
            throw new InvalidOperationException("請開啟 Steam 並登入已設定的帳號。");
        if (Program.TrackerRunning())
        {
            message = "追蹤器已在執行。可從系統匣查看或結束。";
            return;
        }

        using (Process.Start(new ProcessStartInfo(Product.InstalledApp, "--track")
        {
            UseShellExecute = false,
            CreateNoWindow = true
        })) { }
        startWhenSteamReturns = false;
        automaticStartQueued = false;
        message = "追蹤器已啟動。系統匣可以手動切換階段。";
    }

    private void UpdateState(bool allowCommit = true)
    {
        try
        {
            var steam = SteamSession.Read();
            var installation = Program.ReadInstallation();
            bool running = Product.ProcessRunning("steam");
            bool sameAccount = installation != null && steam.LoggedIn && steam.Account == installation.Account;
            bool tracker = Program.TrackerRunning();

            bool gameRunning = pendingRemoval && running && steamToReopen == null && SteamSession.HasRunningGame();
            if (allowCommit && pendingAccount != 0)
            {
                if (pendingRemoval) AdvanceRemoval(steam, running, tracker, gameRunning);
                else if (!running) CommitPending();
                installation = Program.ReadInstallation();
            }
            if (ShouldStart(sameAccount, tracker))
            {
                automaticStartQueued = true;
                BeginInvoke(new Action(() => Execute(StartTracking)));
            }

            install.Visible = start.Visible = remove.Visible = pendingAccount == 0;
            cancel.Visible = pendingAccount != 0;
            cancel.Enabled = !WaitingForAutomaticExit();
            install.Enabled = !tracker;
            start.Enabled = sameAccount && File.Exists(Product.InstalledApp);
            remove.Enabled = File.Exists(Product.ManifestFile);
            if (pendingAccount != 0)
            {
                if (pendingRemoval)
                {
                    summary.Text = "正在移除計時捷徑";
                    steps.Text = RemovalInstructions(steam, tracker, gameRunning);
                }
                else
                {
                    summary.Text = "等待 Steam 關閉以完成設定";
                    steps.Text = "保留此視窗，從 Steam 選單選「退出」一次。\n工具會自動寫入設定，接著請重新開啟 Steam。\n請勿使用「登出帳戶」。";
                }
            }
            else if (installation == null)
            {
                summary.Text = "尚未設定";
                steps.Text = message ?? "登入 Steam 後按「首次設定／修復」。設定只需一次。";
            }
            else
            {
                summary.Text = tracker ? "追蹤器執行中" : sameAccount ? "可以開始追蹤" : "等待 Steam 登入";
                steps.Text = message ?? (sameAccount || tracker
                    ? "偵測到 DAY I 後開始計時，每分鐘更新好友名單。\n「一鍵移除」會停止追蹤並重開 Steam，以移除計時捷徑。"
                    : "請開啟 Steam 並登入剛才設定的帳號。");
            }
        }
        catch (Exception error)
        {
            Product.LogError(error);
            CancelPending();
            message = error.Message;
            install.Visible = start.Visible = remove.Visible = true;
            cancel.Visible = false;
            summary.Text = "設定需要重新確認";
            steps.Text = message;
        }
    }

    private string RemovalInstructions(SteamSession steam, bool tracker, bool gameRunning)
    {
        if (tracker)
            return DateTime.UtcNow - removalWaitStarted < TimeSpan.FromSeconds(5)
                ? "正在結束背景追蹤。"
                : "請在系統匣結束舊版追蹤，移除會接著完成。";
        if (gameRunning) return "等正在執行的遊戲結束後，工具會重開 Steam 並移除捷徑。";
        if (WaitingForAutomaticExit()) return "正在正常關閉 Steam。移除後會重新開啟。";
        if (steamToReopen != null) return "Steam 還在執行。請處理 Steam 的提示，或在 Steam 選單選「退出」。";
        if (!steam.LoggedIn || steam.Account != pendingAccount)
            return "請在目前的 Steam 選單選「退出」，工具會移除原帳號的計時捷徑。";
        return "正在準備移除 Steam 收藏庫中的計時捷徑。";
    }

    private bool ShouldStart(bool sameAccount, bool tracker)
    {
        return startWhenSteamReturns && !automaticStartQueued && sameAccount && !tracker;
    }
}

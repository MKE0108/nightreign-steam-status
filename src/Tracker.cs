using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Windows.Globalization;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;

internal sealed class BannerReader
{
    private static readonly Regex EnglishStart = new Regex(@"^\s*DAY\s*[I1|]\s*[.,]?\s*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex LocalStart = new Regex(@"^\s*(?:第[一1][日天]|[一1]日目)\s*[。.]?\s*$");
    private readonly List<OcrEngine> engines = new List<OcrEngine>();

    internal BannerReader()
    {
        foreach (string language in new[] { "zh-Hant-TW", "en-US", "ja-JP" })
        {
            var engine = OcrEngine.TryCreateFromLanguage(new Language(language));
            if (engine != null) engines.Add(engine);
        }
        if (engines.Count == 0)
        {
            var engine = OcrEngine.TryCreateFromUserProfileLanguages();
            if (engine != null) engines.Add(engine);
        }
        if (engines.Count == 0)
            throw new InvalidOperationException(UiLanguage.Text("Windows 尚無可用 OCR 語言。請在 Windows 語言設定安裝英文或繁體中文的文字辨識。", "Windows text recognition is unavailable. Add English or Traditional Chinese text recognition in Windows language settings."));
    }

    internal static bool ParseStart(string text)
    {
        return text.Normalize(NormalizationForm.FormKC).Split('\n', '\r')
            .Any(line => EnglishStart.IsMatch(line) || LocalStart.IsMatch(Regex.Replace(line, @"\s+", "")));
    }

    private async Task<T> Recognize<T>(Bitmap bitmap, Func<string,T> decode, Predicate<T> found)
    {
        using (var stream = new MemoryStream())
        {
            bitmap.Save(stream, ImageFormat.Bmp);
            stream.Position = 0;
            using (var randomAccess = stream.AsRandomAccessStream())
            {
                BitmapDecoder decoder = await BitmapDecoder.CreateAsync(randomAccess);
                using (var pixels = await decoder.GetSoftwareBitmapAsync())
                {
                    foreach (OcrEngine engine in engines)
                    {
                        var result = await engine.RecognizeAsync(pixels);
                        T value = decode(result.Text);
                        if (found(value)) return value;
                    }
                }
            }
        }
        return default(T);
    }

    internal async Task<bool> IsStart(Bitmap bitmap)
    {
        int[,] variants = { { 125, 0 }, { 125, 195 }, { 125, 215 }, { 165, 195 } };
        for (int i = 0; i < variants.GetLength(0); i++)
        {
            using (var view = NightreignScreen.PrepareBanner(bitmap, variants[i,0], variants[i,1]))
            {
                if (await Recognize(view, ParseStart, value => value)) return true;
            }
        }
        return false;
    }

    internal Task<bool> IsTitle(Bitmap bitmap)
    {
        return Recognize(bitmap, text => Regex.IsMatch(text, @"PRESS\s+ANY\s+BUTTON|按下?任意鍵|按下?任意键",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant), value => value);
    }

    internal Task<bool> IsSummary(Bitmap bitmap)
    {
        return Recognize(bitmap, text => Regex.IsMatch(Regex.Replace(text, @"\s+", ""),
            @"EXPEDITIONRESULTS|出擊結果|出击结果|遠征結果|远征结果|遠征の結果",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant), value => value);
    }
}

internal sealed class Tracker : ApplicationContext
{
    private readonly Installation installation;
    private readonly NotifyIcon tray = new NotifyIcon();
    private readonly ContextMenuStrip menu = new ContextMenuStrip();
    private readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval = 800 };
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private readonly ExpeditionClock expedition = new ExpeditionClock();
    private readonly ToolStripMenuItem automatic;
    private readonly BannerReader reader;
    private readonly EventWaitHandle stopRequested;
    private string current = "";
    private double retryAt;
    private bool currentSeen;
    private bool retiring;
    private double lastFallback = -10;
    private double lastEndCheck = -10;
    private double lastLobbyCheck = -10;
    private bool ended;

    internal Tracker(Installation installation)
    {
        this.installation = installation;
        reader = new BannerReader();
        stopRequested = new EventWaitHandle(false, EventResetMode.ManualReset, Product.TrackerStopEvent);
        tray.Icon = SystemIcons.Information;
        tray.Text = Product.Caption + UiLanguage.Text(" | 等待出擊", " | Waiting for an expedition");
        tray.ContextMenuStrip = menu;

        automatic = new ToolStripMenuItem(UiLanguage.Text("自動辨識", "Automatic detection")) { Checked = true, CheckOnClick = true };
        automatic.CheckedChanged += (sender, args) => { if (automatic.Checked) Reset(); };
        menu.Items.Add(automatic);
        menu.Items.Add(UiLanguage.Text("從 0 分鐘開始", "Start from 0 minutes"), null, (sender, args) => {
            if (!Product.ProcessRunning("nightreign")) return;
            double now = clock.Elapsed.TotalSeconds;
            expedition.Start(now);
            Publish(expedition.Status(now));
        });

        menu.Items.Add(UiLanguage.Text("清除狀態", "Clear status"), null, (sender, args) => Reset());
        menu.Items.Add(UiLanguage.Text("開啟管理視窗", "Open settings"), null, (sender, args) => {
            using (Process.Start(Product.InstalledApp)) { }
        });
        menu.Items.Add(UiLanguage.Text("結束追蹤", "Stop tracking"), null, (sender, args) => ExitThread());
        var markerFolder = Path.GetDirectoryName(Product.Marker);
        Directory.CreateDirectory(markerFolder);
        File.WriteAllText(Product.Marker, "", Disk.Utf8);
        tray.Visible = true;
        timer.Tick += Tick;
        timer.Start();
    }

    private void Reset(bool gameClosed = false)
    {
        expedition.Clear(gameClosed);
        lastFallback = -10;
        Publish(null);
    }

    private void Publish(StageStatus status)
    {
        if (ended) return;
        var steam = status == null ? null : SteamSession.Read();
        bool waitingForSteam = steam != null && (!steam.LoggedIn || steam.Account != installation.Account);
        if (waitingForSteam) status = null;

        double now = clock.Elapsed.TotalSeconds;
        if ((retiring || status == null || current != status.Key) && !RetireCurrent(now)) return;
        if (status == null)
        {
            tray.Text = Product.Caption + (waitingForSteam ? UiLanguage.Text(" | 等待 Steam 登入", " | Waiting for Steam sign-in") : UiLanguage.Text(" | 等待出擊", " | Waiting for an expedition"));
            return;
        }

        if (current == status.Key)
        {
            if (File.Exists(Product.Marker)) File.SetLastWriteTimeUtc(Product.Marker, DateTime.UtcNow);
            else File.WriteAllText(Product.Marker, status.Key, Disk.Utf8);
            bool running = Product.ProcessRunning(current);
            currentSeen |= running;
            if (now >= retryAt && !running)
            {
                currentSeen = false;
                retryAt = now + 15;
                steam.Launch(installation.Shortcuts[current]);
            }
            return;
        }

        File.WriteAllText(Product.Marker, status.Key, Disk.Utf8);
        retryAt = now + 15;
        steam.Launch(installation.Shortcuts[status.Key]);
        current = status.Key;
        tray.Text = status.Title(installation.StatusLanguage);
    }

    private bool RetireCurrent(double now)
    {
        if (current.Length == 0) return true;
        if (!retiring)
        {
            File.WriteAllText(Product.Marker, "", Disk.Utf8);
            retiring = true;
        }
        if (Product.ProcessRunning(current))
        {
            currentSeen = true;
            return false;
        }
        // A Steam launch request can still be pending before the process appears.
        if (!currentSeen && now < retryAt) return false;
        current = "";
        currentSeen = false;
        retiring = false;
        return true;
    }

    private async void Tick(object sender, EventArgs args)
    {
        timer.Stop();
        try
        {
            if (stopRequested.WaitOne(0))
            {
                ExitThread();
                return;
            }
            if (!Product.ProcessRunning("nightreign"))
            {
                Reset(gameClosed: true);
                return;
            }

            double now = clock.Elapsed.TotalSeconds;
            if (expedition.IsRunning && now - lastLobbyCheck >= 1.4)
            {
                lastLobbyCheck = now;
                using (var hud = NightreignScreen.CaptureLobbyHud())
                {
                    if (expedition.ObserveLobby(LobbyHud.IsVisible(hud)))
                    {
                        Publish(null);
                        return;
                    }
                }
            }
            if (automatic.Checked)
            {
                using (var bitmap = NightreignScreen.Capture(false))
                {
                    bool start = false;
                    if (bitmap != null &&
                        (expedition.HasCandidate || NightreignScreen.LooksLikeBanner(bitmap) || now - lastFallback >= 4.8))
                    {
                        lastFallback = now;
                        start = await reader.IsStart(bitmap);
                    }
                    if (ended || !automatic.Checked) return;
                    expedition.ObserveStart(start, now);
                }
            }

            if (expedition.IsRunning && now - lastEndCheck > 5)
            {
                lastEndCheck = now;
                bool expeditionEnded = false;
                using (var title = NightreignScreen.Capture(true))
                {
                    if (title != null) expeditionEnded = await reader.IsTitle(title);
                }
                if (!expeditionEnded && !ended)
                {
                    using (var summary = NightreignScreen.CaptureSummary())
                    {
                        if (summary != null) expeditionEnded = await reader.IsSummary(summary);
                    }
                }
                if (expeditionEnded) Reset();
            }

            Publish(expedition.Status(clock.Elapsed.TotalSeconds));
        }
        catch (Exception error)
        {
            if (ended) return;
            Product.LogError(error);
            automatic.Checked = false;
            Reset();
            tray.Text = Product.Caption + UiLanguage.Text(" | 辨識暫停", " | Detection paused");
        }
        finally
        {
            if (!ended) timer.Start();
        }
    }

    protected override void ExitThreadCore()
    {
        ended = true;
        timer.Stop();
        timer.Dispose();
        stopRequested.Dispose();
        try { File.WriteAllText(Product.Marker, "", Disk.Utf8); }
        catch (IOException error) { Product.LogError(error); }
        tray.Visible = false;
        tray.Dispose();
        menu.Dispose();
        base.ExitThreadCore();
    }
}

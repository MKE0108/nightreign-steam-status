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
    private static readonly Regex EnglishDay = new Regex(@"^\s*DAY\s*([I1|](?:\s*[I1|]){0,2}|[23])\s*[.,]?\s*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex LocalDay = new Regex(@"第([一二三123])[日天]|([一二三123])日目");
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
            throw new InvalidOperationException("Windows 尚無可用 OCR 語言。請在 Windows 語言設定安裝英文或繁體中文的文字辨識。");
    }

    internal static int ParseDay(string text)
    {
        foreach (string line in text.Normalize(NormalizationForm.FormKC).Split('\n', '\r'))
        {
            var english = EnglishDay.Match(line);
            if (english.Success)
            {
                var digits = english.Groups[1].Value;
                if (digits == "2" || digits == "3") return int.Parse(digits, CultureInfo.InvariantCulture);
                return digits.Count(c => !Char.IsWhiteSpace(c));
            }
            var local = LocalDay.Match(Regex.Replace(line, @"\s+", ""));
            if (local.Success)
            {
                string number = local.Groups[1].Success ? local.Groups[1].Value : local.Groups[2].Value;
                if (number == "一" || number == "1") return 1;
                if (number == "二" || number == "2") return 2;
                return 3;
            }
        }
        return 0;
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

    internal async Task<int> Day(Bitmap bitmap)
    {
        int[,] variants = { { 125, 0 }, { 125, 195 }, { 125, 215 }, { 165, 195 } };
        for (int i = 0; i < variants.GetLength(0); i++)
        {
            using (var view = NightreignScreen.PrepareBanner(bitmap, variants[i,0], variants[i,1]))
            {
                int day = await Recognize(view, ParseDay, value => value != 0);
                if (day != 0) return day;
            }
        }
        return 0;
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
    private string current = "";
    private double retryAt;
    private bool currentSeen;
    private bool retiring;
    private double lastFallback = -10;
    private double lastEndCheck = -10;
    private bool ended;

    internal Tracker(Installation installation)
    {
        this.installation = installation;
        reader = new BannerReader();
        tray.Icon = SystemIcons.Information;
        tray.Text = Product.Caption + " | 等待出擊";
        tray.ContextMenuStrip = menu;

        automatic = new ToolStripMenuItem("自動辨識") { Checked = true, CheckOnClick = true };
        automatic.CheckedChanged += (sender, args) => { if (automatic.Checked) Reset(); };
        menu.Items.Add(automatic);
        for (int i = 1; i <= 3; i++)
        {
            int day = i;
            menu.Items.Add(ExpeditionClock.DayName(day) + "（從 0 分鐘開始）", null, (sender, args) => {
                if (!Product.ProcessRunning("nightreign")) return;
                automatic.Checked = false;
                double now = clock.Elapsed.TotalSeconds;
                expedition.Start(day, now);
                Publish(expedition.Status(now));
            });
        }

        menu.Items.Add("清除階段", null, (sender, args) => Reset());
        menu.Items.Add("開啟管理視窗", null, (sender, args) => {
            using (Process.Start(Product.InstalledApp)) { }
        });
        menu.Items.Add("結束追蹤", null, (sender, args) => ExitThread());
        var markerFolder = Path.GetDirectoryName(Product.Marker);
        Directory.CreateDirectory(markerFolder);
        File.WriteAllText(Product.Marker, "", Disk.Utf8);
        tray.Visible = true;
        timer.Tick += Tick;
        timer.Start();
    }

    private void Reset()
    {
        expedition.Start(0, 0);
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
            tray.Text = Product.Caption + (waitingForSteam ? " | 等待 Steam 登入" : " | 等待出擊");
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
        tray.Text = status.Text;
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
            if (!Product.ProcessRunning("nightreign"))
            {
                if (expedition.Day != 0 || expedition.HasCandidate || current.Length > 0) Reset();
                return;
            }

            double now = clock.Elapsed.TotalSeconds;
            if (automatic.Checked)
            {
                using (var bitmap = NightreignScreen.Capture(false))
                {
                    int day = 0;
                    if (bitmap != null &&
                        (expedition.HasCandidate || NightreignScreen.LooksLikeBanner(bitmap) || now - lastFallback >= 4.8))
                    {
                        lastFallback = now;
                        day = await reader.Day(bitmap);
                    }
                    if (ended || !automatic.Checked) return;
                    expedition.ObserveBanner(day, now);
                }
            }

            if (expedition.Day > 0 && now - lastEndCheck > 5)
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
            tray.Text = Product.Caption + " | 辨識暫停";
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
        try { File.WriteAllText(Product.Marker, "", Disk.Utf8); }
        catch (IOException error) { Product.LogError(error); }
        tray.Visible = false;
        tray.Dispose();
        menu.Dispose();
        base.ExitThreadCore();
    }
}

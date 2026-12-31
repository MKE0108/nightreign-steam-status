using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.Win32;

internal static class Product
{
    internal const string Version = "1.2.4";
    internal static string Caption { get { return UiLanguage.Text("黑夜君臨 Steam 狀態", "Nightreign Steam Status"); } }
    internal const string TrackerMutex = @"Local\NightreignSteamStatus";
    internal const string TrackerStopEvent = @"Local\NightreignSteamStatus-Stop";
    internal static readonly string Home = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NightreignSteamStatusApp");
    internal static readonly string PhaseFolder = Path.Combine(Home, "status");
    internal static readonly string Marker = Path.Combine(PhaseFolder, "active-phase.txt");

    internal static readonly string ManifestFile = Path.Combine(Home, "phases.json");
    internal static readonly string InstalledApp = Path.Combine(Home, "NightreignSteamStatus.exe");

    internal static readonly string[] LegacyNames = {
        "黑夜君臨・第一日", "黑夜君臨・第一夜（估）", "黑夜君臨・第二日", "黑夜君臨・第二夜（估）", "黑夜君臨・最終日"
    };

    internal static string ExecutableFor(string name)
    {
        return Path.Combine(PhaseFolder, name + ".exe");
    }

    internal static bool ProcessRunning(string name)
    {
        Process[] processes = Process.GetProcessesByName(name);
        foreach (Process process in processes) process.Dispose();
        return processes.Length != 0;
    }

    internal static void LogError(Exception error)
    {
        try
        {
            Directory.CreateDirectory(Home);
            var log = Path.Combine(Home, "tracker.log");
            if (File.Exists(log) && new FileInfo(log).Length > 512 * 1024)
                File.Delete(log);
            File.AppendAllText(log, DateTimeOffset.Now.ToString("o") + " " + error.GetType().Name + " " +
                error.Message + Environment.NewLine);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}

internal sealed class SteamSession
{
    internal readonly string DirectoryPath;
    internal readonly uint Account;
    internal readonly int Pid;

    private SteamSession(string directoryPath, uint account, int pid)
    {
        DirectoryPath = directoryPath;
        Account = account;
        Pid = pid;
    }

    internal static SteamSession Read()
    {
        string directory = null;
        using (var steam = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam"))
        {
            if (steam != null) directory = steam.GetValue("SteamPath") as string;
        }
        if (!String.IsNullOrWhiteSpace(directory))
            directory = Path.GetFullPath(directory.Replace('/', Path.DirectorySeparatorChar));

        using (var active = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam\ActiveProcess"))
        {
            if (active == null)
                return new SteamSession(directory, 0, 0);

            int account = (int)active.GetValue("ActiveUser", 0);
            int pid = (int)active.GetValue("pid", 0);
            return new SteamSession(directory, unchecked((uint)account), pid);
        }
    }

    internal bool LoggedIn
    {
        get
        {
            if (Pid <= 0 || Account == 0 || String.IsNullOrEmpty(DirectoryPath)) return false;
            try
            {
                using (var process = Process.GetProcessById(Pid))
                    return !process.HasExited && process.ProcessName.Equals("steam", StringComparison.OrdinalIgnoreCase);
            }
            catch (ArgumentException) { return false; }
            catch (InvalidOperationException) { return false; }
        }
    }

    internal string ShortcutFile(uint account)
    {
        if (String.IsNullOrEmpty(DirectoryPath) || account == 0 ||
            !File.Exists(Path.Combine(DirectoryPath, "steam.exe")))
            throw new InvalidOperationException(UiLanguage.Text("找不到可用的 Steam 安裝或玩家帳號。", "Could not find Steam or the configured account."));

        string folder = Path.Combine(DirectoryPath, "userdata", account.ToString(
            System.Globalization.CultureInfo.InvariantCulture), "config");
        if (!Directory.Exists(folder))
            throw new DirectoryNotFoundException(UiLanguage.Text("找不到這個 Steam 帳號的本機設定資料夾。", "Could not find the local settings folder for this Steam account."));
        return Path.Combine(folder, "shortcuts.vdf");
    }

    internal static bool HasRunningGame()
    {
        if (Product.ProcessRunning("nightreign")) return true;
        using (var client = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam"))
        {
            if (client != null && Convert.ToInt32(client.GetValue("RunningAppID", 0)) != 0) return true;
        }
        using (var apps = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam\Apps"))
        {
            if (apps == null) return false;
            foreach (string name in apps.GetSubKeyNames())
            {
                using (var app = apps.OpenSubKey(name))
                    if (app != null && Convert.ToInt32(app.GetValue("Running", 0)) == 1) return true;
            }
        }
        return false;
    }

    internal void RequestExit()
    {
        if (!LoggedIn) throw new InvalidOperationException(UiLanguage.Text("請先確認 Steam 帳號仍在登入狀態，或正常退出 Steam。", "Make sure Steam is signed in, or exit Steam normally."));
        if (HasRunningGame()) throw new InvalidOperationException(UiLanguage.Text("請先結束正在執行的遊戲，再移除追蹤工具。", "Close the running game before changing the tracker setup."));
        StartClient("-shutdown");
    }

    internal void Reopen()
    {
        if (!Product.ProcessRunning("steam")) StartClient("");
    }

    internal void Launch(ulong id)
    {
        if (LoggedIn) StartClient("-silent steam://launch/" +
            id.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    private void StartClient(string arguments)
    {
        if (String.IsNullOrWhiteSpace(DirectoryPath) || !File.Exists(Path.Combine(DirectoryPath, "steam.exe")))
            throw new InvalidOperationException(UiLanguage.Text("請先安裝 Steam，再按一鍵安裝。", "Install Steam first, then use One-click install."));
        using (Process.Start(new ProcessStartInfo(Path.Combine(DirectoryPath, "steam.exe"), arguments)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            WindowStyle = ProcessWindowStyle.Hidden
        })) { }
    }
}

internal sealed class Installation
{
    public uint Account { get; set; }
    public Dictionary<string, ulong> Shortcuts { get; set; }
    public string Language { get; set; }

    internal string StatusLanguage { get { return Language ?? UiLanguage.Traditional; } }

    internal bool IsValid()
    {
        return Account != 0 && Shortcuts != null && Shortcuts.Count == ExpeditionClock.Statuses.Length &&
            ExpeditionClock.Statuses.All(status => Shortcuts.ContainsKey(status.Key) && (Shortcuts[status.Key] & 0xffffffffUL) == 0x02000000UL);
    }
}

internal static class Disk
{
    internal static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);

    internal static void Replace(string name, byte[] contents, Action beforeCommit = null, string backupPath = null)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(name));
        string stage = name + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(stage, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(contents, 0, contents.Length);
                stream.Flush(true);
            }
            if (beforeCommit != null) beforeCommit();
            if (File.Exists(name)) File.Replace(stage, name, backupPath, true);
            else File.Move(stage, name);
        }
        finally { if (File.Exists(stage)) File.Delete(stage); }
    }
}

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.Win32;

internal static class Product
{
    internal const string Version = "1.0.0";
    internal const string Caption = "黑夜君臨 Steam 狀態";
    internal const string TrackerMutex = @"Local\NightreignSteamStatus";
    internal static readonly string Home = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NightreignSteamStatusApp");
    internal static readonly string PhaseFolder = Path.Combine(Home, "status");
    internal static readonly string Marker = Path.Combine(PhaseFolder, "active-phase.txt");

    internal static readonly string ManifestFile = Path.Combine(Home, "phases.json");
    internal static readonly string InstalledApp = Path.Combine(Home, "NightreignSteamStatus.exe");
    internal static readonly string[] Keys = { "day1", "night1", "day2", "night2", "day3" };
    internal static readonly string[] Names = {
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
            throw new InvalidOperationException("找不到可用的 Steam 安裝或玩家帳號。");

        string folder = Path.Combine(DirectoryPath, "userdata", account.ToString(
            System.Globalization.CultureInfo.InvariantCulture), "config");
        if (!Directory.Exists(folder))
            throw new DirectoryNotFoundException("找不到這個 Steam 帳號的本機設定資料夾。");
        return Path.Combine(folder, "shortcuts.vdf");
    }

    internal void Launch(ulong id)
    {
        if (!LoggedIn) return;
        using (Process.Start(new ProcessStartInfo(
            Path.Combine(DirectoryPath, "steam.exe"), "-silent steam://launch/" +
            id.ToString(System.Globalization.CultureInfo.InvariantCulture))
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

    internal bool IsValid()
    {
        return Account != 0 && Shortcuts != null &&
            Product.Keys.All(key => Shortcuts.ContainsKey(key) && (Shortcuts[key] & 0xffffffffUL) == 0x02000000UL);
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

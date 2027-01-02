using System;
using System.Drawing;
using System.IO;
using System.Linq;

internal static class ReleaseChecks
{
    [STAThread]
    private static void Main(string[] args)
    {
        CheckShortcutLifecycle();
        CheckLibraryVisibility();
        CheckRemovalCommit();
        CheckTracker();
        CheckExpeditionTransitions();
        CheckLobbyEnd();

        if (args.Length > 0 && File.Exists(args[0])) CheckActualShortcutFile(args[0]);
        if (args.Length > 1 && Directory.Exists(args[1])) CheckActualHud(args[1]);
        Console.WriteLine("Release checks passed.");
    }

    private static void CheckShortcutLifecycle()
    {
        var tree = new ValveNode();
        var menu = new ValveNode();
        var other = new ValveNode();
        other.Add("appid", 0xfaaa0000U);
        other.Add("AppName", ExpeditionClock.At(0).Title(UiLanguage.Traditional));
        other.Add("Exe", "\"D:\\Games\\a-different-app.exe\"");
        other.Add("tags", new ValveNode());
        tree.Add("shortcuts", menu);
        menu.Add("0", other);
        byte[] original = ShortcutStore.Serialize(tree);
        var temp = Path.Combine(Path.GetTempPath(), "NightreignReleaseCheck-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temp);
        try
        {
            var folder = Path.Combine(temp, "status");
            var legacy = new ValveNode();
            legacy.Add("appid", 0xfaaa0001U);
            legacy.Add("AppName", Product.LegacyNames[0]);
            legacy.Add("Exe", "\"" + Path.Combine(folder, Product.LegacyNames[0] + ".exe") + "\"");
            menu.Add("1", legacy);
            var previousMinute = new ValveNode();
            previousMinute.Add("appid", 0xfaaa0002U);
            previousMinute.Add("AppName", "黑夜君臨・第二日・60+ 分鐘");
            previousMinute.Add("Exe", "\"" + Path.Combine(folder, "day2-m60.exe") + "\"");
            menu.Add("2", previousMinute);
            var installed = ShortcutStore.UpdateTree(tree, folder, 1, false, UiLanguage.Traditional);
            Require(installed.IsValid() && installed.Shortcuts.Count == 60, "60 valid shortcut IDs");
            Require(menu.Fields.Count == 61 && ReferenceEquals(menu.Fields[0].Value, other), "existing same-name shortcut preserved");
            Require(menu.Fields.All(field => !ReferenceEquals(field.Value, legacy) && !ReferenceEquals(field.Value, previousMinute)),
                "upgrade removes both previous shortcut formats");
            var rows = menu.Fields.Skip(1).Select(field => (ValveNode)field.Value).ToArray();
            Require(rows.Select(row => (string)row.Get("AppName"))
                .SequenceEqual(ExpeditionClock.Statuses.Select(status => status.Title(UiLanguage.Traditional))), "shortcut display titles match elapsed times");
            Require(rows.All(row => (uint)row.Get("IsHidden") == 1U), "time shortcuts marked hidden in the library");
            var originalInstalled = ShortcutStore.Serialize(tree);
            var repeated = ShortcutStore.UpdateTree(tree, folder, 1, false, UiLanguage.Traditional);
            Require(installed.Shortcuts.All(pair => repeated.Shortcuts[pair.Key] == pair.Value), "reinstall uses the same IDs");
            Require(originalInstalled.SequenceEqual(ShortcutStore.Serialize(tree)), "reinstall leaves menu unchanged");

            var translated = ShortcutStore.UpdateTree(tree, folder, 1, false, UiLanguage.English);
            Require(translated.StatusLanguage == UiLanguage.English && translated.Shortcuts.Count == 60 &&
                installed.Shortcuts.All(pair => translated.Shortcuts[pair.Key] == pair.Value),
                "language changes keep the same Steam shortcut IDs");
            Require((string)other.Get("AppName") == ExpeditionClock.At(0).Title(UiLanguage.Traditional) &&
                rows.Select(row => (string)row.Get("AppName"))
                   .SequenceEqual(ExpeditionClock.Statuses.Select(status => status.Title(UiLanguage.English))),
                "only tracker shortcuts are translated");
            Require(new Installation().StatusLanguage == UiLanguage.Traditional, "previous installations retain their shortcut language");

            var file = Path.Combine(temp, "shortcuts.vdf");
            var backup = Path.Combine(temp, "backup.vdf");
            Disk.Replace(file, original);
            Disk.Replace(file, originalInstalled, backupPath: backup);
            Require(File.ReadAllBytes(backup).SequenceEqual(original), "backup is identical to original");
            Require(File.ReadAllBytes(file).SequenceEqual(originalInstalled), "replacement committed");
            var roundtrip = ShortcutStore.Parse(File.ReadAllBytes(file));
            ShortcutStore.UpdateTree(roundtrip, folder, 1, true);
            Require(ShortcutStore.Serialize(roundtrip).SequenceEqual(original), "uninstall only removes product shortcuts");

            var marker = Path.Combine(temp, "marker");
            var now = DateTime.UtcNow;
            var firstMinute = ExpeditionClock.At(0);
            var nextMinute = ExpeditionClock.At(60);
            File.WriteAllText(marker, firstMinute.Key);
            File.SetLastWriteTimeUtc(marker, now);
            Require(PhaseShortcut.ReadPhase(marker, now) == firstMinute.Key, "fresh phase marker accepted");
            Require(PhaseShortcut.ReadPhase(marker, now.AddSeconds(16)) == null, "old phase marker expires");
            File.WriteAllText(marker, "");
            File.SetLastWriteTimeUtc(marker, now);
            Require(PhaseShortcut.ReadPhase(marker, now) == "", "empty marker tells the previous shortcut to exit");
            File.WriteAllText(marker, nextMinute.Key);
            File.SetLastWriteTimeUtc(marker, now);
            Require(PhaseShortcut.ReadPhase(marker, now) == nextMinute.Key, "next minute takes over the phase marker");
        }
        finally
        {
            foreach (var file in Directory.GetFiles(temp)) File.Delete(file);
            Directory.Delete(temp);
        }
        Console.WriteLine("Install, reinstall, backup, removal and phase expiry verified against isolated test files.");
    }

    private static void CheckLibraryVisibility()
    {
        string json = "{\"favorite\":{\"id\":\"favorite\",\"added\":[400],\"removed\":[]},"
            + "\"hidden\":{\"id\":\"hidden\",\"added\":[432,4026531839],\"removed\":[170,777]}}";
        string escaped = json.Replace("\"", "\\\"");
        string config = "\"UserLocalConfigStore\"\r\n{\r\n\t\"WebStorage\"\r\n\t{\r\n"
            + "\t\t\"user-collections\"\t\t\"" + escaped + "\"\r\n\t}\r\n\t\"Other\"\t\t\"unchanged\"\r\n}\r\n";
        var original = Disk.Utf8.GetBytes(config);
        var oldIds = new System.Collections.Generic.HashSet<uint> { 4026531839U, 777U };
        var newIds = new System.Collections.Generic.HashSet<uint> { 4026531840U, 4026531841U };
        var installed = LibraryVisibility.Update(original, oldIds, newIds);
        var result = Disk.Utf8.GetString(installed);
        Require(result.Contains(@"\""added\"":[432,4026531840,4026531841]") &&
            result.Contains(@"\""removed\"":[170]"), "only tool IDs updated in Steam's hidden collection");
        Require(result.Contains(@"\""favorite\"":{\""id\"":\""favorite\"",\""added\"":[400]") &&
            result.Contains("\"Other\"\t\t\"unchanged\""), "other collection and settings retained");
        Require(ReferenceEquals(installed, LibraryVisibility.Update(installed, newIds, newIds)), "repair is idempotent");

        var none = new System.Collections.Generic.HashSet<uint>();
        var removed = LibraryVisibility.Update(installed, newIds, none);
        Require(Disk.Utf8.GetString(removed).Contains(@"\""added\"":[432]"), "uninstall retains other hidden games");
        var fresh = LibraryVisibility.Update(null, none, newIds);
        Require(Disk.Utf8.GetString(fresh).Contains("\"WebStorage\"") &&
            Disk.Utf8.GetString(fresh).Contains(@"\""added\"":[4026531840,4026531841]"),
            "fresh setup creates the hidden collection");
        Console.WriteLine("Hidden shortcuts verified with existing, fresh and removed installations.");
    }

    private static void CheckRemovalCommit()
    {
        var root = Path.Combine(Path.GetTempPath(), "NightreignRemovalCheck-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var file = Path.Combine(root, "shortcuts.vdf");
            var library = Path.Combine(root, "localconfig.vdf");
            var helpers = Path.Combine(root, "status");
            var shortcuts = new ValveNode();
            var menu = new ValveNode();
            var other = new ValveNode();
            other.Add("appid", 0xfaaa0000U);
            other.Add("Exe", "\"D:\\Games\\a-different-app.exe\"");
            menu.Add("0", other);
            shortcuts.Add("shortcuts", menu);
            byte[] baseline = ShortcutStore.Serialize(shortcuts);
            File.WriteAllBytes(file, baseline);
            var installation = ShortcutStore.Commit(file, helpers, 1, false, () => false);
            byte[] installedAliases = File.ReadAllBytes(file);
            byte[] installedLibrary = File.ReadAllBytes(library);
            Require(installation.Shortcuts.Count == 60, "setup writes all shortcuts");
            Require(Disk.Utf8.GetString(installedLibrary).Contains("hidden"), "setup hides the shortcuts");

            bool refused = false;
            try { ShortcutStore.Commit(file, helpers, 1, true, () => true); }
            catch (InvalidOperationException) { refused = true; }
            Require(refused && installedAliases.SequenceEqual(File.ReadAllBytes(file)) &&
                installedLibrary.SequenceEqual(File.ReadAllBytes(library)), "removal waits until Steam has exited");

            ShortcutStore.Commit(file, helpers, 1, true, () => false);
            Require(File.ReadAllBytes(file).SequenceEqual(baseline), "removal preserves unrelated shortcuts");
            Require(Disk.Utf8.GetString(File.ReadAllBytes(library)).Contains(@"\""added\"":[]"),
                "removal clears the tool's hidden shortcut IDs");
            Require(Directory.GetFiles(root, "shortcuts.nightreign-backup-*.vdf")
                .Any(path => File.ReadAllBytes(path).SequenceEqual(installedAliases)), "removal backs up installed shortcuts");
            Require(Directory.GetFiles(root, "localconfig.nightreign-backup-*.vdf")
                .Any(path => File.ReadAllBytes(path).SequenceEqual(installedLibrary)), "removal backs up the hidden list");

            int backups = Directory.GetFiles(root, "*.nightreign-backup-*.vdf").Length;
            ShortcutStore.Commit(file, helpers, 1, true, () => false);
            Require(Directory.GetFiles(root, "*.nightreign-backup-*.vdf").Length == backups,
                "removing again leaves configuration unchanged");
        }
        finally
        {
            foreach (var file in Directory.GetFiles(root)) File.Delete(file);
            Directory.Delete(root);
        }
        Console.WriteLine("One-click removal storage verified on temporary files.");
    }

    private static void CheckTracker()
    {
        Require(ExpeditionClock.At(59.9).Key == "run-m00" &&
            ExpeditionClock.At(60).Title(UiLanguage.Traditional) == "黑夜君臨・遊戲內（1 分鐘）" &&
            ExpeditionClock.At(60).Title(UiLanguage.English) == "Nightreign · In game (1 min)" &&
            ExpeditionClock.At(3599.999).Key == "run-m59" &&
            ExpeditionClock.At(3600) == null, "minute rollover and one-hour expiry");

        using (var asset = typeof(Program).Assembly.GetManifestResourceStream("PhaseShortcut.exe"))
            Require(asset != null && asset.ReadByte() == 'M' && asset.ReadByte() == 'Z', "helper embedded as executable");
        var reader = new EndScreenReader();
        using (var image = new Bitmap(550, 110))
        using (var graphics = Graphics.FromImage(image))
        using (var font = new Font("Arial", 28))
        {
            graphics.Clear(Color.Black);
            graphics.DrawString("Expedition Results", font, Brushes.White, 10, 20);
            Require(reader.IsSummary(image).GetAwaiter().GetResult(), "result heading clears the timer");
        }
        Console.WriteLine("Embedded helper, results OCR and minute timing verified.");
    }

    private static void CheckExpeditionTransitions()
    {
        var expedition = new ExpeditionClock();
        expedition.ObserveRune(true, 10);
        Require(expedition.Status(10) == null, "one positive sample leaves the status clear");
        expedition.ObserveRune(false, 11);
        expedition.ObserveRune(true, 15);
        Require(expedition.Status(15) == null, "a missed sample clears the first match");
        expedition.ObserveRune(true, 16);
        Require(expedition.Status(74.9).Key == "run-m00" &&
            expedition.Status(75).Key == "run-m01", "the timer starts at the first of two matches");

        expedition.ObserveRune(false, 80);
        expedition.ObserveRune(true, 120);
        expedition.ObserveRune(true, 121);
        Require(expedition.Status(135).Key == "run-m02", "HUD changes never reset a running timer");

        Require(expedition.Status(3614.9).Key == "run-m59" &&
            expedition.Status(3615) == null && expedition.NeedsEndCheck, "the hour cap ends display but keeps checking for the lobby");
        expedition.ObserveRune(true, 3616);
        expedition.ObserveRune(true, 3617);
        Require(expedition.Status(3617) == null, "the same expedition does not restart after expiry");
        Require(!expedition.ObserveLobby(true) && expedition.ObserveLobby(true), "the lobby rearms an expired timer");

        expedition.ObserveRune(true, 3620);
        expedition.ObserveRune(true, 3621);
        Require(expedition.Status(3621).Key == "run-m00", "another expedition can start after a confirmed end");
        expedition.StopUntilEnd();
        expedition.ObserveRune(true, 3622);
        expedition.ObserveRune(true, 3623);
        Require(expedition.Status(3623) == null, "clearing manually prevents an immediate restart");
        expedition.Clear();
        expedition.ObserveRune(true, 3624);
        expedition.ObserveRune(true, 3625);
        Require(expedition.Status(3625).Key == "run-m00", "a title screen or game exit can rearm detection");
        Console.WriteLine("Rune confirmation, stable timing, expiry and rearming verified.");
    }

    private static void CheckLobbyEnd()
    {
        var clock = new ExpeditionClock();
        Require(!clock.ObserveLobby(true), "lobby does not start a timer");
        clock.Start(30);
        Require(!clock.ObserveLobby(true) && clock.IsRunning, "one lobby image does not stop the timer");
        Require(!clock.ObserveLobby(false), "a missed image resets lobby confirmation");
        Require(!clock.ObserveLobby(true) && clock.IsRunning, "confirmation requires consecutive images");
        Require(clock.ObserveLobby(true) && clock.Status(36) == null, "confirmed lobby clears the active expedition");
        clock.ObserveRune(true, 45);
        clock.ObserveRune(true, 46);
        Require(clock.Status(46).Key == "run-m00", "the next expedition starts after returning to the lobby");

        Require(!HudIconMatcher.RoundtableCurrency.IsVisible(null), "no screen capture does not count as a lobby");
        using (var image = new Bitmap(69, 53))
        using (var graphics = Graphics.FromImage(image))
        using (var font = new Font("Arial", 14))
        {
            graphics.Clear(Color.FromArgb(18, 23, 33));
            Require(!HudIconMatcher.RoundtableCurrency.IsVisible(image), "a blank HUD strip is not a lobby");
            graphics.DrawString("10485", font, Brushes.White, 13, 14);
            Require(!HudIconMatcher.RoundtableCurrency.IsVisible(image), "currency digits without the icon are ignored");
            graphics.Clear(Color.FromArgb(18, 23, 33));
            graphics.DrawEllipse(Pens.White, 14, 13, 22, 22);
            Require(!HudIconMatcher.RoundtableCurrency.IsVisible(image), "a plain bright circle is not the lobby icon");
        }
        Console.WriteLine("Lobby confirmation, timer clearing and non-icon rejection verified.");
    }

    private static void CheckActualShortcutFile(string fixture)
    {
        byte[] data = File.ReadAllBytes(fixture);
        Require(ShortcutStore.Serialize(ShortcutStore.Parse(data)).SequenceEqual(data),
            "real Steam shortcut file round-trips byte for byte");
        Console.WriteLine("Existing Steam shortcut file round-trips read-only.");
    }

    private static void Require(bool result, string description)
    {
        if (!result) throw new InvalidOperationException(description);
    }

    private static void CheckActualHud(string folder)
    {
        string[] scenes = Directory.GetFiles(folder, "*.jpg");
        string[] lobbyCrops = Directory.GetFiles(folder, "roundtable-*.png");
        Require(scenes.Any(file => Path.GetFileName(file).StartsWith("rune-")) &&
            scenes.Any(file => Path.GetFileName(file).StartsWith("outside-")), "HUD fixtures cover expeditions and other screens");
        foreach (string file in scenes)
        using (var image = new Bitmap(file))
        {
            string name = Path.GetFileName(file);
            CheckHudRegion(image, name, HudIconMatcher.ExpeditionRune, name.StartsWith("rune-"), "rune");
            CheckHudRegion(image, name, HudIconMatcher.RoundtableCurrency,
                name == "outside-lobby.jpg" || name == "outside-training.jpg", "currency");
        }
        foreach (string file in lobbyCrops)
        using (var image = new Bitmap(file))
        {
            double score = HudIconMatcher.RoundtableCurrency.Similarity(image);
            Console.WriteLine("{0} currency: {1:F3}", Path.GetFileName(file), score);
            Require(score >= HudIconMatcher.RoundtableCurrency.MinimumSimilarity, Path.GetFileName(file));
        }
        Console.WriteLine("Both HUD matchers verified on recorded expeditions, lobby and non-gameplay screens.");
        ReplayRecordedExpedition(folder);
    }

    private static void ReplayRecordedExpedition(string folder)
    {
        var clock = new ExpeditionClock();
        string[] inGame = { "rune-hollow-entry.jpg", "rune-hollow-map.jpg" };
        string[] inLobby = { "outside-lobby.jpg", "outside-training.jpg" };
        for (int i = 0; i < inGame.Length; i++)
        using (var image = new Bitmap(Path.Combine(folder, inGame[i])))
        using (var rune = CropHudRegion(image, HudIconMatcher.ExpeditionRune))
        using (var currency = CropHudRegion(image, HudIconMatcher.RoundtableCurrency))
        {
            clock.ObserveRune(HudIconMatcher.ExpeditionRune.IsVisible(rune), 10 + i);
            Require(clock.IsRunning == (i == 1), "the second recorded rune frame starts the timer");
            Require(!clock.ObserveLobby(HudIconMatcher.RoundtableCurrency.IsVisible(currency)),
                "an expedition frame cannot confirm the lobby");
        }
        for (int i = 0; i < inLobby.Length; i++)
        using (var image = new Bitmap(Path.Combine(folder, inLobby[i])))
        using (var currency = CropHudRegion(image, HudIconMatcher.RoundtableCurrency))
            Require(clock.ObserveLobby(HudIconMatcher.RoundtableCurrency.IsVisible(currency)) == (i == 1),
                "the second recorded currency frame clears the timer");

        Require(clock.Status(14) == null, "recorded return to the Roundtable leaves no active timer");
        Console.WriteLine("Recorded expedition-to-Roundtable transition verified.");
    }

    private static Bitmap CropHudRegion(Bitmap image, HudIconMatcher matcher)
    {
        var region = matcher.RegionAt1080p;
        var atScale = new Rectangle(
            region.Left * image.Width / 1920, region.Top * image.Height / 1080,
            region.Width * image.Width / 1920, region.Height * image.Height / 1080);
        return image.Clone(atScale, System.Drawing.Imaging.PixelFormat.Format24bppRgb);
    }

    private static void CheckHudRegion(Bitmap image, string name, HudIconMatcher matcher, bool expected, string label)
    {
        using (var hud = CropHudRegion(image, matcher))
        {
            double score = matcher.Similarity(hud);
            Console.WriteLine("{0} {1}: {2:F3}", name, label, score);
            Require((score >= matcher.MinimumSimilarity) == expected, name + " " + label);
            using (var larger = new Bitmap(hud, hud.Width * 4, hud.Height * 4))
                Require(matcher.IsVisible(larger) == expected, name + " " + label + " at a larger capture size");
        }
    }
}

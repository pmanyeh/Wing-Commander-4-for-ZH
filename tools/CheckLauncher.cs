using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

// Installs light and full copies from a real original into a temporary folder on
// the same drive, exercises every launcher operation, then removes the folder.
internal static class CheckLauncher
{
    static int count;
    static void Is(bool ok, string what)
    {
        if (!ok) throw new Exception("失敗：" + what);
        ++count;
    }

    static void Fails(Action action, string what)
    {
        try { action(); }
        catch (IOException) { ++count; return; }
        catch (InvalidDataException) { ++count; return; }
        throw new Exception("應該要拒絕：" + what);
    }

    static string Snapshot(string game)
    {
        return String.Join("\n", new DirectoryInfo(game).EnumerateFiles("*", SearchOption.AllDirectories)
            .OrderBy(f => f.FullName).Select(f => f.FullName + " " + f.Length + " " + f.LastWriteTimeUtc.Ticks + " " + f.Attributes));
    }

    // The smallest save the game's format allows: INFO, then PLYR.
    static byte[] Save(byte disc)
    {
        var data = new List<byte>(Encoding.ASCII.GetBytes("FORM"));
        data.AddRange(new byte[] { 0, 0, 0, 56 });
        data.AddRange(Encoding.ASCII.GetBytes("SAVEINFO"));
        data.AddRange(new byte[] { 0, 0, 0, 8, 9, 0, 0, 0, disc, 0, 0, 0 });
        data.AddRange(Encoding.ASCII.GetBytes("PLYR"));
        data.AddRange(new byte[] { 0, 0, 0, 23 });
        data.AddRange(new byte[24]);
        data[7] = (byte)(data.Count - 8);
        return data.ToArray();
    }

    static byte[] Named(params string[] names)
    {
        var index = Installation.BlankIndex();
        for (int i = 0; i < names.Length; ++i) Encoding.ASCII.GetBytes(names[i]).CopyTo(index, 24 + 52 * i + 8);
        return index;
    }

    static string[] Lines(string game, string name) { return File.ReadAllLines(Path.Combine(game, name), Encoding.GetEncoding(28591)); }

    static void CheckSettings(string game)
    {
        string options = Path.Combine(game, "SFOSAVED.DAT");
        var flight = File.ReadAllBytes(options);
        var player = Lines(game, "wc4w_en_ingame.ini");
        var main = Lines(game, "wc4w_en.ini");
        var s = new Settings(game);
        Is(s.Opacity == 55 && s.Sensitivity == 100 && !s.Relative && s.DisableIme && s.Mouse == 2 && s.Range == 100 && s.Device == 1 && s.Wheel && !s.SourceMovies, "預設值");
        Func<string, string> wheel = name => Installation.Get(Installation.PlayerSettings(game), "MOUSE_SPACE", name);
        Action<string, string> bind = (up, down) => {
            string text = Installation.Set(Installation.PlayerSettings(game), "MOUSE_SPACE", "MOUSE_WHEEL_UP", up);
            Installation.WritePlayerSettings(game, Installation.Set(text, "MOUSE_SPACE", "MOUSE_WHEEL_DOWN", down));
        };
        byte[] shipped = File.ReadAllBytes(Path.Combine(game, "wc4w_en_ingame.ini"));
        Is(wheel("MOUSE_WHEEL_UP") == null, "原版沒有設定滾輪");
        Installation.FixWheel(game);
        Is(wheel("MOUSE_WHEEL_UP") == "18" && wheel("MOUSE_WHEEL_DOWN") == "19", "啟動時補上滾輪");
        bind("38", "0");
        Installation.FixWheel(game);
        s = new Settings(game);
        s.SaveFlight();
        Is(!s.Wheel && wheel("MOUSE_WHEEL_UP") == "38" && wheel("MOUSE_WHEEL_DOWN") == "0", "保留玩家自訂的滾輪");
        s = new Settings(game) { Wheel = true };
        s.SaveFlight();
        Is(new Settings(game).Wheel && wheel("MOUSE_WHEEL_UP") == "18" && wheel("MOUSE_WHEEL_DOWN") == "19", "開啟滾輪油門");
        s = new Settings(game) { Wheel = false };
        s.SaveFlight();
        Installation.FixWheel(game);
        Is(!new Settings(game).Wheel && wheel("MOUSE_WHEEL_UP") == "0" && wheel("MOUSE_WHEEL_DOWN") == "0", "關閉後不會再打開");
        File.WriteAllBytes(Path.Combine(game, "wc4w_en_ingame.ini"), shipped);
        s = new Settings(game);
        s.SaveFlight();
        s.SaveGame();
        Is(File.ReadAllBytes(options).SequenceEqual(flight) && Lines(game, "wc4w_en.ini").SequenceEqual(main), "沒改就不變");
        Is(player.Where(l => l.Length > 0 && !l.StartsWith("DEAD_ZONE") && !l.StartsWith("WINDOWED")).All(l => Lines(game, "wc4w_en_ingame.ini").Contains(l)), "保留玩家的其他設定");

        s.Opacity = 0; s.Sensitivity = 75; s.Relative = true; s.Mouse = 0; s.Range = 40; s.Stick = 7; s.Invert = true; s.Device = 2;
        s.SaveFlight();
        s.Windowed = true; s.DisableIme = false; s.SmoothGui = false; s.SmoothHud = false; s.Music = false;
        s.SaveGame();
        s = new Settings(game);
        Is(s.Opacity == 0 && s.Sensitivity == 75 && s.Relative && s.Mouse == 0 && s.Range == 40 && s.Stick == 7 && s.Invert && s.Device == 2, "飛行設定");
        Is(s.Windowed && !s.DisableIme && !s.SmoothGui && !s.SmoothHud && !s.Music, "遊戲設定");
        Is(Lines(game, "wc4w_en_ingame.ini").Count(l => l == "[WC4_ZH]") == 1 && Lines(game, "wc4w_en_ingame.ini").Count(l => l.StartsWith("DEAD_ZONE=")) == 2, "ini 沒有重複");
        var changed = File.ReadAllBytes(options);
        Is(changed.Skip(20).SequenceEqual(flight.Skip(20)) && changed[4] == 0 && changed[8] == 1, "只改操控裝置，無敵和關閉碰撞不變");
        Is(Lines(game, "wc4w_en.ini").Length == main.Length && Lines(game, "wc4w_en.ini").Where((l, i) => l != main[i]).Count() == 3, "主設定只改三行");

        File.WriteAllBytes(options, new byte[12]);
        s = new Settings(game);
        Is(s.Device == -1, "無法辨識的操控設定");
        s.SaveFlight();
        Is(File.ReadAllBytes(options).Length == 12, "無法辨識時不改寫");
        s.Device = 1;
        Fails(s.SaveFlight, "改寫無法辨識的操控設定");
        File.WriteAllBytes(options, flight);
        s = new Settings(game) { Opacity = 55, Sensitivity = 100, Relative = false, Mouse = 2, Range = 100, Stick = 2, Invert = false,
            Windowed = false, DisableIme = true, SmoothGui = true, SmoothHud = true, Music = true };
        s.SaveFlight();
        s.SaveGame();
        Is(Lines(game, "wc4w_en.ini").SequenceEqual(main), "還原預設值");
    }

    static void CheckSource(string game, string original, string patch)
    {
        var s = new Settings(game);
        s.SourceMovies = true;
        s.SaveGame();
        Fails(() => Installation.MissingMovies(game), "還沒有原始母帶");
        // Added to a copy from before a subtitle existed, then updated.
        string added = @"\subtitles\sc_1200d.en.srt";
        File.Delete(Path.Combine(game, Installation.UpscaledFolder + added));
        Installation.AddSource(game, original, n => { });
        Is(Installation.Update(game, patch) == 2 && File.Exists(Path.Combine(game, Installation.SourceFolder + added)), "舊副本加入原始母帶後再更新");
        Installation.CheckInstalled(game);
        Is(Installation.MissingMovies(game).Length == 0, "原始母帶影片齊全");
        string movie = Path.Combine(game, Installation.SourceFolder, "SC_0010B.mp4");
        File.Move(movie, movie + ".bak");
        Is(Installation.MissingMovies(game).SequenceEqual(new[] { "SC_0010B.mp4" }) && Installation.Library(game).Count == 244, "缺少一段影片");
        File.Move(movie + ".bak", movie);
        Fails(() => Installation.AddSource(game, original, n => { }), "重複加入原始母帶");
        var library = Installation.Library(game);
        Is(library.Count == 245 && library.All(c => c.Movie.Contains(Installation.SourceFolder) && c.Script.Contains("-->")), "鑑賞室用原始母帶");
        string srt = library[0].Subtitles;
        Is(File.ReadAllText(srt) == File.ReadAllText(srt.Replace(Installation.SourceFolder, Installation.UpscaledFolder)), "同一份中文字幕");
        File.WriteAllText(srt, "old");
        Is(Installation.Update(game, patch) == 1 && File.ReadAllText(srt) != "old", "原始母帶的字幕一起更新");
        s.SourceMovies = false;
        s.SaveGame();
        library = Installation.Library(game);
        Is(library.Count == 245 && library.All(c => c.Movie.Contains(Installation.UpscaledFolder)) && Installation.HasSource(game), "切回升頻版，保留原始母帶");
        Is(library.Count(c => c.Match("狂人")) > 0 && library.Count(c => c.Match("sc_0010a")) == 1, "搜尋台詞與編號");
        Console.WriteLine("輕量安裝加原始母帶：" + Installation.Size(game));
    }

    // A stand-in for the store: real program files, its own saves.
    static void CheckStores(string copy, string temp, string game)
    {
        string store = Path.Combine(temp, "平台", "WC4_Enhanced"), profile = Path.Combine(temp, "平台設定");
        Directory.CreateDirectory(Path.Combine(store, "Master_FMVs_Upscaled"));
        foreach (string name in new[] { "wc4dvd.exe", "dwrap.dll", "WSG_NDX.WSG", @"Master_FMVs_Upscaled\sc_0010a.mp4" }) File.Copy(Path.Combine(game, name), Path.Combine(store, name));
        string ini = Path.Combine(store, "wc4w_en.ini"), text = File.ReadAllText(Path.Combine(copy, "wc4w_en.ini"), Encoding.GetEncoding(28591));
        File.WriteAllText(ini, text, Encoding.GetEncoding(28591));
        var sources = new GameSources(profile);
        sources.Add("Steam", store);
        Func<Installation.Store> open = () => new Installation.Store(copy, "Steam", sources, profile);
        Fails(() => new Installation.Store(copy, "GOG", sources, profile), "沒有安裝的平台");
        var link = open();
        Is(link.Target == store && !Installation.Store.Auto(copy, "Steam"), "平台存檔位置，預設不自動複製");
        Fails(() => link.Transfer(false, n => true), "從沒有存檔的平台匯入");
        Is(link.Transfer(true, n => false) == null && Installation.SaveFiles(store).Length == 0, "取消複製");
        Is(link.Transfer(true, n => true) != null && new Installation.SaveSet(store).Stamp == new Installation.SaveSet(copy).Stamp, "複製到平台");
        Is(!File.Exists(Path.Combine(store, "00000102.WSG")) && File.Exists(Path.Combine(copy, "00000102.WSG")), "不複製任務暫存檔");
        Is(!Directory.GetDirectories(store, ".saves-*").Any(), "沒有殘留暫存");

        // Automatic copies only continue from the agreed state.
        Is(!link.Start(n => false) && !Installation.Store.Auto(copy, "Steam") && link.Start(n => true) && Installation.Store.Auto(copy, "Steam"), "開啟自動複製");
        var before = new Installation.SaveSet(copy);
        Is(link.Transfer(true, null, before) == null, "沒有新進度");
        File.WriteAllBytes(Path.Combine(copy, "00000009.WSG"), Save(4));
        Is(link.Transfer(true, null, before) != null && File.Exists(Path.Combine(store, "00000009.WSG")), "自動複製新進度");
        Func<string, string> play = code => {
            using (var process = Process.Start(new ProcessStartInfo("cmd.exe", "/c exit " + code) { UseShellExecute = false, CreateNoWindow = true }))
                return Launcher.AfterGame(process, before, new[] { "Steam" }, profile, () => sources);
        };
        before = new Installation.SaveSet(copy);
        Is(play("0") == "", "離開遊戲後沒有新進度");
        File.WriteAllBytes(Path.Combine(copy, "00000009.WSG"), Save(3));
        Is(play("1").Contains("沒有正常結束") && new Installation.SaveSet(store).Content == before.Content, "遊戲當掉時不複製");
        Is(play("0").Contains("已複製") && new Installation.SaveSet(store).Content == new Installation.SaveSet(copy).Content, "離開遊戲後自動複製");
        before = new Installation.SaveSet(copy);
        File.WriteAllBytes(Path.Combine(store, "00000010.WSG"), Save(5));
        File.WriteAllBytes(Path.Combine(copy, "00000009.WSG"), Save(5));
        Fails(() => open().Transfer(true, null, before), "平台進度變動後自動覆寫");
        Is(File.Exists(Path.Combine(store, "00000010.WSG")), "平台的新進度還在");
        int backups = Directory.GetFiles(Installation.BackupFolder(copy), "WC4-*.zip").Length;
        Is(link.Transfer(false, n => n.Contains("比較新")) != null && File.Exists(Path.Combine(copy, "00000010.WSG")), "從平台匯入");
        Is(Directory.GetFiles(Installation.BackupFolder(copy), "WC4-*.zip").Length == backups + 1, "匯入前備份");
        File.WriteAllBytes(Path.Combine(store, "00000011.WSG"), new byte[40]);
        Fails(() => link.Transfer(true, n => true), "平台有無法辨識的存檔");
        File.Delete(Path.Combine(store, "00000011.WSG"));
        // A file in use must leave the whole set as it was.
        string stamp = new Installation.SaveSet(store).Stamp;
        File.WriteAllBytes(Path.Combine(copy, "00000009.WSG"), Save(6));
        using (File.Open(Path.Combine(store, "WSG_NDX.WSG"), FileMode.Open, FileAccess.Read, FileShare.Read))
            Fails(() => link.Transfer(true, n => true), "平台存檔使用中");
        Is(new Installation.SaveSet(store).Stamp == stamp && !Directory.GetDirectories(store, ".saves-*").Any(), "失敗時還原");
        Installation.Store.Stop(copy, "Steam");
        Is(!Installation.Store.Auto(copy, "Steam"), "關閉自動複製");

        // GOG keeps its saves in AppData, which appears with the first start.
        File.WriteAllText(ini, text.Replace("UAC_AWARE=0", "UAC_AWARE=2"), Encoding.GetEncoding(28591));
        Fails(() => open(), "GOG 還沒有啟動過");
        Directory.CreateDirectory(profile);
        Is(open().Target == profile, "GOG 存檔位置");

        // Back to the two saves the rest of the test expects.
        foreach (string name in new[] { "00000009.WSG", "00000010.WSG" }) File.Delete(Path.Combine(copy, name));
    }

    static string Digest(byte[] data)
    {
        using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(data)).Replace("-", "").ToLowerInvariant();
    }

    // What GitHub answers for a release that holds this ZIP.
    static OnlineRelease Answer(byte[] zip, string tag = "v9.8.7", string more = "", string name = "WC4-ZH-9.8.7-Windows.zip")
    {
        string asset = "{\"name\":\"" + name + "\",\"size\":" + zip.Length + ",\"digest\":\"sha256:" + Digest(zip) + "\"}";
        string text = "{\"tag_name\":\"" + tag + "\",\"draft\":false,\"prerelease\":" + (more == "preview" ? "true" : "false") +
            ",\"assets\":[" + (more == "twice" ? asset + "," : "") + asset + "]}";
        return OnlineRelease.Parse(new MemoryStream(Encoding.UTF8.GetBytes(text)));
    }

    static byte[] Kit(byte[] exe, params string[] names)
    {
        var data = new MemoryStream();
        using (var zip = new ZipArchive(data, ZipArchiveMode.Create, true))
            foreach (string name in names)
                using (var output = zip.CreateEntry(name).Open()) output.Write(exe, 0, exe.Length);
        return data.ToArray();
    }

    static void CheckOnline(string temp)
    {
        string[] order = { "0.9.0-beta9", "0.9.0-beta16", "0.9.0", "1.0.0-beta1", "1.0.0", "1.0.1", "1.1.0", "10.0.0" };
        Is(order.Select(OnlineRelease.Number).SequenceEqual(order.Select(OnlineRelease.Number).OrderBy(v => v)) && order.Select(OnlineRelease.Number).Distinct().Count() == order.Length, "版本先後");
        Is(new[] { null, "", "1.0", "v1.0.0", "1.0.0 ", "1.0.0\n", "1.0.0-rc1" }.All(v => OnlineRelease.Number(v) == null) && OnlineRelease.Number(Launcher.Version) != null, "看不懂的版本號");

        string folder = Path.Combine(temp, "線上 更新"), file = Path.Combine(temp, "kit.exe");
        Directory.CreateDirectory(folder);
        var options = new CompilerParameters { GenerateExecutable = true, OutputAssembly = file };
        var built = new Microsoft.CSharp.CSharpCodeProvider().CompileAssemblyFromSource(options,
            "[assembly: System.Reflection.AssemblyInformationalVersion(\"9.8.7\")] class A { static void Main() { } }");
        Is(!built.Errors.HasErrors, "測試用啟動器");
        byte[] exe = File.ReadAllBytes(file);
        string[] names = { "WC4-ZH.exe", "README.txt", "01_使用說明與新增功能.pdf", "Patch/dwrap.dll", "Patch/zh-TW/fonts/a.ttf" };
        byte[] good = Kit(exe, names);
        var release = Answer(good);
        Is(release.Version == "9.8.7" && release.Newer && !Answer(good, "v0.0.1", "", "WC4-ZH-0.0.1-Windows.zip").Newer, "新版與舊版");
        Fails(() => Answer(good, "v9.8.7", "preview"), "測試版發行");
        Fails(() => Answer(good, "v9.8.7", "twice"), "重複的安裝包");
        Fails(() => Answer(good, "v9.8.7-beta1"), "標籤格式不符");
        Fails(() => Answer(good, "v9.8.7", "", "WC4-ZH-9.8.7-Mac-AppleSilicon.zip"), "沒有 Windows 安裝包");
        Fails(() => Answer(new byte[0]), "空的安裝包");
        Fails(() => OnlineRelease.Parse(new MemoryStream(Encoding.UTF8.GetBytes("<html>"))), "不是 JSON");

        string made = release.Extract(new MemoryStream(good), folder);
        Is(made == Path.Combine(folder, @"WC4-ZH-9.8.7-Windows\WC4-ZH.exe") && names.All(n => File.ReadAllBytes(Path.Combine(Path.GetDirectoryName(made), n)).SequenceEqual(exe)), "解壓縮新版");
        Fails(() => release.Extract(new MemoryStream(good), folder), "覆蓋已有的新版資料夾");
        Fails(() => release.Download(folder, n => { }), "下載到已有的新版資料夾");
        Directory.Delete(Path.GetDirectoryName(made), true);
        byte[] broken = (byte[])good.Clone();
        broken[good.Length / 2] ^= 1;
        Fails(() => release.Extract(new MemoryStream(broken), folder), "SHA-256 不符");
        Fails(() => release.Extract(new MemoryStream(good, 0, good.Length - 1), folder), "下載不完整");
        foreach (string bad in new[] { "../WC4-ZH.txt", "Patch/../../a.txt", "Patch\\..\\..\\a.txt", "C:/a.txt", "/a.txt", "Patch//a", "Patch/a.", "Patch/a:b", "other.exe", "sub/a.txt", "README.txt" })
        {
            byte[] zip = Kit(exe, names.Concat(new[] { bad }).ToArray());
            Fails(() => Answer(zip).Extract(new MemoryStream(zip), folder), "安裝包裡的 " + bad);
        }
        foreach (string missing in new[] { "WC4-ZH.exe", "Patch/dwrap.dll" })
        {
            byte[] zip = Kit(exe, names.Where(n => n != missing).ToArray());
            Fails(() => Answer(zip).Extract(new MemoryStream(zip), folder), "安裝包缺少 " + missing);
        }
        Fails(() => Answer(good, "v9.8.6", "", "WC4-ZH-9.8.6-Windows.zip").Extract(new MemoryStream(good), folder), "啟動器版本和發行不同");
        Is(!Directory.EnumerateFileSystemEntries(folder).Any() && !File.Exists(Path.Combine(temp, "a.txt")), "拒絕後沒有殘留檔案");
    }

    static Dictionary<string, string> Contents(string copy)
    {
        string backups = Installation.BackupFolder(copy);
        return new DirectoryInfo(copy).EnumerateFiles("*", SearchOption.AllDirectories)
            .Where(f => !f.FullName.StartsWith(backups) && f.Extension != ".mp4" && f.Extension.ToLowerInvariant() != ".tre")
            .ToDictionary(f => f.FullName, f => Digest(File.ReadAllBytes(f.FullName)));
    }

    static bool Same(Dictionary<string, string> a, Dictionary<string, string> b) { return a.Count == b.Count && a.All(p => b.ContainsKey(p.Key) && b[p.Key] == p.Value); }

    // A copy from before this feature: no version file, an old program, old and missing subtitles.
    static void CheckHistory(string copy, string patch)
    {
        string stamp = Path.Combine(copy, "WC4-ZH.version"), dll = Path.Combine(copy, "dwrap.dll");
        string srt = Path.Combine(copy, @"vob\subtitles\sc_0010a.en.srt"), gone = Path.Combine(copy, @"Master_FMVs_Source\subtitles\sc_1200d.en.srt");
        string font = Directory.GetFiles(Path.Combine(copy, @"zh-TW\fonts"), "*.ttf").Single();
        Is(Installation.CopyVersion(copy) == Launcher.Version, "副本記下版本");
        var current = Contents(copy);
        Func<bool> complete = () => Same(Contents(copy), current.ToDictionary(p => p.Key, p => p.Key == stamp ? Digest(File.ReadAllBytes(stamp)) : p.Value));  // the version file also names the backup
        File.Delete(stamp);
        Is(Installation.CopyVersion(copy) == null && Installation.LastUpdate(copy) == null, "沒有版本紀錄");
        Fails(() => Installation.UndoUpdate(copy), "沒有可以還原的更新");
        Is(Installation.Update(copy, patch) == 0 && complete(), "檔案相同時只補上版本");
        File.Delete(stamp);
        File.WriteAllText(dll, "old build");
        File.WriteAllText(srt, "old");
        File.Delete(gone);
        File.Delete(font);
        var old = Contents(copy);

        using (File.Open(srt, FileMode.Open, FileAccess.Read, FileShare.Read)) Fails(() => Installation.Update(copy, patch), "更新時檔案使用中");
        Is(Same(Contents(copy), old), "更新失敗時還原");
        Is(Installation.Update(copy, patch) == 4 && complete(), "更新並補回缺檔");
        Installation.CheckInstalled(copy);
        string backup = Installation.LastUpdate(copy), list = Path.Combine(backup, "restore.tsv");
        var updated = Contents(copy);
        Action<string> refuse = what => { var now = Contents(copy); Fails(() => Installation.UndoUpdate(copy), what); Is(Same(Contents(copy), now), what + "，檔案不變"); };
        byte[] record = File.ReadAllBytes(list), kept = File.ReadAllBytes(Path.Combine(backup, "dwrap.dll")), fresh = File.ReadAllBytes(dll);
        File.AppendAllText(list, "wc4dvd.exe\t-\t-\r\n");
        refuse("還原清單被更動");
        File.WriteAllBytes(list, record);
        File.WriteAllText(Path.Combine(backup, "dwrap.dll"), "changed");
        refuse("備份被更動");
        File.WriteAllBytes(Path.Combine(backup, "dwrap.dll"), kept);
        File.WriteAllText(dll, "changed");
        refuse("更新後又有變動");
        File.WriteAllBytes(dll, fresh);
        using (File.Open(srt, FileMode.Open, FileAccess.Read, FileShare.Read)) refuse("還原時檔案使用中");
        Is(Same(Contents(copy), updated), "拒絕還原後維持新版");
        Installation.UndoUpdate(copy);
        Is(Same(Contents(copy), old) && !File.Exists(font) && !File.Exists(gone) && Installation.LastUpdate(copy) == null, "還原到更新前");
        Is(!Directory.GetDirectories(Installation.BackupFolder(copy), "*.undo*").Any() && !Directory.GetDirectories(Installation.BackupFolder(copy), "*.new").Any(), "沒有殘留暫存");

        // Even without the program and the fonts, the version file still marks it as our copy.
        Installation.Update(copy, patch);
        File.Delete(dll);
        Directory.Delete(Path.GetDirectoryName(font), true);
        Fails(() => Installation.CheckInstalled(copy), "中文化檔案缺少");
        Is(Installation.Update(copy, patch) > 2, "補回程式和字型");
        Installation.CheckInstalled(copy);
        // Undo goes back one update at a time.
        Installation.UndoUpdate(copy);
        Is(!File.Exists(dll) && Installation.LastUpdate(copy) != null, "還原後回到上一次更新的紀錄");
        Installation.Update(copy, patch);

        string[] lines = File.ReadAllLines(stamp);
        File.WriteAllLines(stamp, new[] { "99.0.0", lines[1], lines[2] });
        Fails(() => Installation.CheckInstalled(copy), "用舊啟動器開新副本");
        Fails(() => Installation.Update(copy, patch), "把新副本降版");
        Fails(() => Installation.UndoUpdate(copy), "用舊啟動器還原新副本");
        File.WriteAllText(stamp, "???");
        Fails(() => Installation.Update(copy, patch), "版本紀錄損毀");
        File.WriteAllLines(stamp, new[] { "0.9.0-beta1", lines[1], lines[2] });
        Is(Installation.Update(copy, patch) == 0 && File.ReadAllLines(stamp).SequenceEqual(lines), "只更新版本，保留還原紀錄");
        Is(complete(), "存檔、設定和遊戲檔案不變");
    }

    // Real requests. Until WC4 has a release, the WC3 one goes through everything up to the final look inside the ZIP.
    static int Online()
    {
        string folder = Path.Combine(Path.GetTempPath(), "WC4-ZH-online-" + Process.GetCurrentProcess().Id);
        Directory.CreateDirectory(folder);
        try
        {
            try { Console.WriteLine("四代：最新正式版 " + OnlineRelease.Check().Version); }
            catch (IOException ex) { Console.WriteLine("四代：" + ex.Message); }
            OnlineRelease.Repo = "pmanyeh/Wing-Commander-3-for-ZH";
            OnlineRelease.Kit = "WC3-ZH";
            var release = OnlineRelease.Check();
            int last = 0;
            try { release.Download(folder, n => last = n); throw new Exception("應該要拒絕三代的安裝包"); }
            catch (InvalidDataException ex) { Is(ex.Message.Contains("版本或內容不符") && last == 90, "下載三代安裝包：" + ex.Message); }
            Is(!Directory.EnumerateFileSystemEntries(folder).Any(), "沒有殘留檔案");
            Console.WriteLine("三代 " + release.Version + "：下載、SHA-256 與解壓縮正常，並認出不是四代的安裝包");
            return 0;
        }
        finally { Directory.Delete(folder, true); }
    }

    static int Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        if (args[0] == "online") return Online();
        string game = args[0], patch = args[1];
        // A Chinese name with spaces is what players will have.
        Installation.GameProcess = "WC4-ZH 測試";
        string temp = Path.Combine(Path.GetPathRoot(game), "WC4-ZH 啟動器測試 " + Process.GetCurrentProcess().Id);
        string light = Path.Combine(temp, "輕量", "WC4_Enhanced"), full = Path.Combine(temp, "完整", "WC4_Enhanced");
        string before = Snapshot(game);
        Directory.CreateDirectory(temp);
        try
        {
            CheckOnline(temp);
            string roaming = Path.Combine(temp, "roaming");
            Directory.CreateDirectory(roaming);
            var clock = Stopwatch.StartNew();
            int last = -1;
            Installation.Install(game, patch, light, roaming, true, true, n => { Is(n >= last && n <= 100, "進度"); last = n; });
            Is(last == 100, "進度到 100");
            Console.WriteLine("輕量安裝 {0:0} 秒", clock.Elapsed.TotalSeconds);
            Installation.CheckInstalled(light);
            Is(Installation.Light(light), "輕量標記");
            Fails(() => Installation.CheckCopy(game), "把原版當成副本");
            Fails(() => Installation.Install(game, patch, light, roaming, true, true, n => { }), "覆蓋現有副本");
            Fails(() => Installation.Install(game, patch, Path.Combine(Path.GetDirectoryName(game), "x"), roaming, true, true, n => { }), "裝進原版目錄");
            Is(!Directory.EnumerateDirectories(Path.GetDirectoryName(light)).Any(d => d.Contains(".tmp-")), "沒有殘留暫存資料夾");

            string ini = File.ReadAllText(Path.Combine(light, "wc4w_en.ini"), Encoding.GetEncoding(28591));
            Is(ini.Contains("\nUAC_AWARE=0") && ini.Contains("\nPATH=Master_FMVs_Upscaled\\") && ini.Contains("\nEXT=mp4"), "ini");
            Is(ini.Split('\n').Count(l => l.StartsWith("UAC_AWARE=")) == 1 && ini.Split('\n').Count(l => l.StartsWith("PATH=")) == 1, "ini 沒有重複");
            var config = File.ReadAllBytes(Path.Combine(light, "WC4.CFG"));
            Is(BitConverter.ToInt32(config, 0x72) == 0 && BitConverter.ToInt32(config, 0x76) == 1, "英文語系與字幕");

            Is(Installation.Arguments(false) == "-L0" && Installation.Arguments(true) == "-L0 -chicken", "啟動參數");
            CheckSettings(light);
            CheckSource(light, game, patch);

            // Saves. The original may hold real ones, which the install has brought along.
            var brought = Installation.SaveFiles(light);
            var origin = Installation.OriginalSaves(game, roaming);
            Is(brought.Length == origin.Length && brought.All(f => origin.Any(o => o.Name == f.Name && File.ReadAllBytes(o.FullName).SequenceEqual(File.ReadAllBytes(f.FullName)))), "匯入原版存檔");
            Is(brought.All(f => Installation.Title(light, f).Trim().Length > 0), "匯入的存檔有名稱");
            Console.WriteLine("匯入原版存檔 {0} 筆", brought.Length);
            foreach (var save in brought) File.Delete(save.FullName);
            Fails(() => Installation.Backup(light), "沒有存檔可備份");
            File.WriteAllBytes(Path.Combine(light, "00000000.WSG"), Save(1));
            File.WriteAllBytes(Path.Combine(light, "00000001.WSG"), Save(6));
            File.WriteAllBytes(Path.Combine(light, "00000102.WSG"), Save(1));
            File.WriteAllBytes(Path.Combine(light, "00000003.WSG"), new byte[80]);
            File.WriteAllBytes(Path.Combine(light, "00000004.WSG"), Save(7));
            File.WriteAllBytes(Path.Combine(light, "WSG_NDX.WSG"), Named("First", "Second"));
            Is(Installation.SaveFiles(light).Length == 2, "只列出有效的手動存檔");
            Is(Installation.SaveFiles(light).Select(f => Installation.Title(light, f)).OrderBy(n => n).SequenceEqual(new[] { "First", "Second" }), "存檔名稱");
            string zip = Installation.Backup(light);
            File.Delete(Path.Combine(light, "00000001.WSG"));
            File.WriteAllBytes(Path.Combine(light, "00000005.WSG"), Save(2));
            Is(!Installation.Restore(light, zip, n => false) && File.Exists(Path.Combine(light, "00000005.WSG")), "取消還原");
            Is(Installation.Restore(light, zip, n => n == 2) && Installation.SaveFiles(light).Length == 2, "還原");
            Is(!File.Exists(Path.Combine(light, "00000005.WSG")), "還原會取代整組");
            Is(Directory.GetFiles(Path.Combine(light, "WC4-ZH-Backups"), "*.zip").Length == 2, "還原前自動備份");
            string bad = Path.Combine(temp, "bad.zip");
            using (var archive = ZipFile.Open(bad, ZipArchiveMode.Create))
                using (var output = archive.CreateEntry("..\\00000000.WSG").Open()) output.Write(Save(1), 0, 10);
            Fails(() => Installation.Restore(light, bad, n => true), "ZIP 路徑跳脫");
            Is(Installation.SaveFiles(light).Length == 2, "拒絕後存檔不變");

            // Update puts back changed files and keeps saves and settings.
            string srt = Path.Combine(light, @"vob\subtitles\sc_0010a.en.srt");
            File.WriteAllText(srt, "old");
            Is(Installation.Update(light, patch) == 1 && File.ReadAllText(srt) != "old", "更新");
            Is(Installation.Update(light, patch) == 0 && Installation.SaveFiles(light).Length == 2, "已是最新");
            File.Delete(Path.Combine(light, @"vob\subtitles\sc_1200d.en.srt"));
            Is(Installation.Update(light, patch) == 1 && File.Exists(Path.Combine(light, @"vob\subtitles\sc_1200d.en.srt")), "更新時補上新增的字幕檔");
            File.WriteAllText(Path.Combine(light, "dwrap.dll"), "old build");
            Fails(() => Installation.CheckInstalled(light), "舊版程式");
            Is(Installation.Update(light, patch) == 1, "更新程式");
            Installation.CheckInstalled(light);

            CheckHistory(light, patch);

            CheckStores(light, temp, game);

            // GOG style: mode 2 keeps saves and options in AppData.
            string fake = Path.Combine(temp, "store", "WC4_Enhanced");
            Directory.CreateDirectory(fake);
            foreach (string name in new[] { "wc4w_en.ini", "WC4.CFG", "SFOSAVED.DAT", "wc4w_en_ingame.ini" }) File.Copy(Path.Combine(light, name), Path.Combine(fake, name));
            File.WriteAllText(Path.Combine(fake, "wc4w_en.ini"), ini.Replace("UAC_AWARE=0", "UAC_AWARE=2"), Encoding.GetEncoding(28591));
            File.WriteAllBytes(Path.Combine(roaming, "00000007.WSG"), Save(3));
            Is(Installation.OriginalSaves(fake, roaming).Length == 1 && Installation.OriginalSaves(light, roaming).Length == 2, "依 ini 找存檔位置");

            clock.Restart();
            Installation.Install(game, patch, full, roaming, false, false, n => { });
            Console.WriteLine("完整安裝 {0:0} 秒", clock.Elapsed.TotalSeconds);
            Is(!Installation.Light(full) && Installation.SaveFiles(full).Length == 0, "完整安裝，不匯入存檔");
            Is(File.ReadAllBytes(Path.Combine(full, "WSG_NDX.WSG")).SequenceEqual(Installation.BlankIndex()), "空白存檔索引");
            Installation.AddSource(full, game, n => { });
            Is(!File.Exists(Path.Combine(full, ".wc4-zh-shared-v1")) && Directory.GetFiles(Path.Combine(full, Installation.SourceFolder), "*.mp4").Length == 278, "複製原始母帶");
            Console.WriteLine("完整安裝加原始母帶 {0:0} 秒，{1}", clock.Elapsed.TotalSeconds, Installation.Size(full));
            Is(Snapshot(game) == before, "原版的檔案、時間與屬性都沒有變");
        }
        catch (Exception ex)
        {
            Console.WriteLine(ex.Message + "\n" + ex.StackTrace);
            return 1;
        }
        finally
        {
            Directory.Delete(temp, true);
        }
        Is(Snapshot(game) == before, "刪除副本後原版沒有變");
        Console.WriteLine("通過 {0} 項檢查：{1}", count, game);
        return 0;
    }
}

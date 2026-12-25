using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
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

    static int Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        string game = args[0], patch = args[1];
        // A Chinese name with spaces is what players will have.
        string temp = Path.Combine(Path.GetPathRoot(game), "WC4-ZH 啟動器測試 " + Process.GetCurrentProcess().Id);
        string light = Path.Combine(temp, "輕量", "WC4_Enhanced"), full = Path.Combine(temp, "完整", "WC4_Enhanced");
        string before = Snapshot(game);
        Directory.CreateDirectory(temp);
        try
        {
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

            foreach (bool on in new[] { true, false }) { Installation.SetWindowed(light, on); Is(Installation.Windowed(light) == on, "視窗模式"); }

            // Cheats: only the two known values change.
            string sfo = Path.Combine(light, "SFOSAVED.DAT");
            var options = File.ReadAllBytes(sfo);
            Is(!new Installation.FlightOptions(light).Invulnerable, "預設沒有無敵");
            new Installation.FlightOptions(light) { Invulnerable = true, NoCollisions = true }.Save(light);
            var changed = File.ReadAllBytes(sfo);
            Is(changed.Length == options.Length && Enumerable.Range(0, options.Length).Where(i => changed[i] != options[i]).SequenceEqual(new[] { 0x28, 0x2C }), "密技位置");
            new Installation.FlightOptions(light) { Invulnerable = false, NoCollisions = false }.Save(light);
            Is(File.ReadAllBytes(sfo).SequenceEqual(options), "取消密技後復原");
            Is(Installation.Arguments(false) == "-L0" && Installation.Arguments(true) == "-L0 -chicken", "啟動參數");

            // Saves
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
            File.WriteAllText(Path.Combine(light, "dwrap.dll"), "old build");
            Fails(() => Installation.CheckInstalled(light), "舊版程式");
            Is(Installation.Update(light, patch) == 1, "更新程式");
            Installation.CheckInstalled(light);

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
            Is(Snapshot(game) == before, "原版的檔案、時間與屬性都沒有變");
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

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32.SafeHandles;

// Builds a separate Chinese copy from an installed 30th Anniversary Edition.
// The store installation is only ever read.
internal static partial class Installation
{
    internal const string Folder = "WC4_Enhanced", Exe = "wc4dvd.exe";
    const string Dll = "dwrap.dll", MainIni = "wc4w_en.ini", PlayerIni = "wc4w_en_ingame.ini";
    const string Config = "WC4.CFG", Options = "SFOSAVED.DAT", Index = "WSG_NDX.WSG";
    const string SharedIndex = ".wc4-zh-shared-v1", Backups = "WC4-ZH-Backups";
    static readonly Dictionary<string, string> Original = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    static readonly Dictionary<string, string> Patch = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    internal static long FullSize;

    static Installation()
    {
        using (var reader = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("files.tsv")))
        {
            string line;
            while ((line = reader.ReadLine()) != null)
            {
                var row = line.Split('\t');
                (row[0] == "game" ? Original : Patch).Add(row[1], row[2]);
                FullSize += Int64.Parse(row[3]);
            }
        }
    }

    static void Verify(string folder, string name, string digest)
    {
        string path = Path.Combine(folder, name);
        if (!File.Exists(path)) throw new FileNotFoundException("缺少檔案：" + path);
        if (digest == "-") return;
        using (var input = File.OpenRead(path))
        using (var sha = new SHA256Cng())
        {
            string actual = BitConverter.ToString(sha.ComputeHash(input)).Replace("-", "");
            if (!String.Equals(actual, digest, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("版本不符或檔案已修改：" + path);
        }
    }

    static bool Same(string folder, string name, string digest)
    {
        try { Verify(folder, name, digest); return true; }
        catch (InvalidDataException) { return false; }
        catch (FileNotFoundException) { return false; }
    }

    internal static void Idle()
    {
        foreach (var process in Process.GetProcessesByName("wc4dvd"))
            using (process) throw new IOException("請先關閉遊戲，再進行這項操作。");
    }

    internal static void CheckOriginal(string game)
    {
        Verify(game, Exe, Original[Exe]);
        Verify(game, Dll, Original[Dll]);
        if (!File.Exists(Path.Combine(game, @"Master_FMVs_Upscaled\sc_0010a.mp4")))
            throw new InvalidDataException("找不到高畫質影片，請確認已完整安裝 30 週年版。");
    }

    // Never update or restore saves into a store installation by mistake.
    internal static void CheckCopy(string game)
    {
        Verify(game, Exe, Original[Exe]);
        if (ReadMode(game) != 0 || !Directory.Exists(Path.Combine(game, @"zh-TW\fonts")) || Same(game, Dll, Original[Dll]))
            throw new InvalidDataException("這不是獨立的中文副本：" + game);
    }

    internal static void CheckInstalled(string game)
    {
        CheckCopy(game);
        foreach (var item in Patch)
            if (!item.Key.EndsWith(".srt") && !Same(game, item.Key, item.Value))
                throw new InvalidDataException("中文化檔案與這個啟動器的版本不同，請先按「更新中文化檔案」。");
        CheckShared(game);
    }

    // ---- Settings. A one-byte encoding keeps the comments untouched.
    static readonly Encoding Bytes = Encoding.GetEncoding(28591);

    static Regex Key(string section, string name)
    {
        return new Regex(@"(?ims)^\[" + section + @"\][^\[]*?^" + Regex.Escape(name) + @"[ \t]*=[ \t]*([^\r\n;]*)");
    }

    static string Get(string text, string section, string name)
    {
        var match = Key(section, name).Match(text);
        return match.Success ? match.Groups[1].Value.Trim() : null;
    }

    static string Set(string text, string section, string name, string value)
    {
        var match = Key(section, name).Match(text);
        if (match.Success)
            return text.Remove(match.Groups[1].Index, match.Groups[1].Length).Insert(match.Groups[1].Index, value);
        var head = Regex.Match(text, @"(?im)^\[" + section + @"\][^\r\n]*\r?\n");
        if (!head.Success) throw new InvalidDataException("設定檔缺少 [" + section + "]。");
        return text.Insert(head.Index + head.Length, name + "=" + value + "\r\n");
    }

    static string ReadIni(string folder, string name) { return Bytes.GetString(File.ReadAllBytes(Path.Combine(folder, name))); }
    static void WriteIni(string folder, string name, string text) { Replace(Path.Combine(folder, name), Bytes.GetBytes(text)); }

    // Write next to the file and swap, so a failure never leaves half a file.
    static void Replace(string path, byte[] data)
    {
        string temp = path + ".new";
        File.WriteAllBytes(temp, data);
        if (File.Exists(path)) File.Replace(temp, path, null);
        else File.Move(temp, path);
    }

    static int ReadMode(string game)
    {
        string value = Get(ReadIni(game, MainIni), "MAIN", "UAC_AWARE");
        if (value != "0" && value != "1" && value != "2")
            throw new InvalidDataException("無法確認存檔位置，請檢查 " + Path.Combine(game, MainIni) + " 的 UAC_AWARE。");
        return value[0] - '0';
    }

    // GOG keeps saves in AppData, Steam next to the game. Follow the ini, not the store name.
    static string Profile(string game, string roaming)
    {
        int mode = ReadMode(game);
        string programs = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles) + "\\";
        bool redirected = mode == 2 || mode == 1 && game.StartsWith(programs, StringComparison.OrdinalIgnoreCase);
        return redirected && Directory.Exists(roaming) ? roaming : game;
    }

    internal static bool Windowed(string game) { return Get(ReadIni(game, PlayerIni), "MAIN", "WINDOWED") == "1"; }
    internal static void SetWindowed(string game, bool on)
    {
        if (Windowed(game) != on) WriteIni(game, PlayerIni, Set(ReadIni(game, PlayerIni), "MAIN", "WINDOWED", on ? "1" : "0"));
    }

    static string Newest(string game, string profile, string name)
    {
        string path = Path.Combine(profile, name);
        return File.Exists(path) ? path : Path.Combine(game, name);
    }

    static void Preferences(string game, string profile, string destination, bool importSaves)
    {
        string main = Set(ReadIni(game, MainIni), "MAIN", "UAC_AWARE", "0");
        // Not passed as /movies_path=: with -chicken the game reads that as its own -m option.
        main = Set(Set(main, "MOVIES", "PATH", @"Master_FMVs_Upscaled\"), "MOVIES", "EXT", "mp4");
        WriteIni(destination, MainIni, main);
        Copy(Newest(game, profile, PlayerIni), Path.Combine(destination, PlayerIni));
        Copy(Newest(game, profile, Options), Path.Combine(destination, Options));

        // 0x72 is the language (0 English, which carries the Chinese text), 0x76 the movie subtitles.
        var config = File.ReadAllBytes(Newest(game, profile, Config));
        if (config.Length < 0x7A) throw new InvalidDataException("WC4.CFG 格式不符。");
        BitConverter.GetBytes(0).CopyTo(config, 0x72);
        BitConverter.GetBytes(1).CopyTo(config, 0x76);
        File.WriteAllBytes(Path.Combine(destination, Config), config);

        foreach (string source in new[] { game, profile }.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            string folder = Path.Combine(source, "controllers");
            if (!Directory.Exists(folder)) continue;
            foreach (string path in Directory.GetFiles(folder, "*.joy"))
                Copy(path, Path.Combine(destination, "controllers", Path.GetFileName(path)));
        }
        var saves = importSaves ? SaveFiles(profile) : new FileInfo[0];
        foreach (var file in saves) Copy(file.FullName, Path.Combine(destination, file.Name));
        string index = Path.Combine(profile, Index);
        if (saves.Length > 0 && File.Exists(index)) Copy(index, Path.Combine(destination, Index));
        else File.WriteAllBytes(Path.Combine(destination, Index), BlankIndex());
    }

    static void Copy(string source, string destination)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(destination));
        File.Copy(source, destination, true);
        File.SetAttributes(destination, FileAttributes.Normal);
    }

    // ---- Light installs share read-only data through NTFS hard links.
    // Nothing that is patched, configured or written during play may be linked.
    static bool Shareable(string name)
    {
        return name.EndsWith(".tre", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".mp4", StringComparison.OrdinalIgnoreCase);
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool CreateHardLink(string newName, string existingName, IntPtr security);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool GetFileTime(SafeFileHandle file, IntPtr created, IntPtr accessed, out long written);

    // Directory entries of other links can be stale, so ask the open file.
    static string Stamp(string path)
    {
        long written;
        using (var file = File.OpenRead(path))
        {
            if (!GetFileTime(file.SafeFileHandle, IntPtr.Zero, IntPtr.Zero, out written)) throw new IOException("無法檢查：" + path);
            return file.Length + "\t" + written;
        }
    }

    static void Link(string source, string destination)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(destination));
        if ((File.GetAttributes(source) & (FileAttributes.ReadOnly | FileAttributes.ReparsePoint)) != 0)
            throw new IOException("來源是唯讀檔案或連結，請改用完整安裝。\r\n" + source);
        if (!CreateHardLink(destination, source, IntPtr.Zero))
            throw new IOException("無法共用檔案（Windows 錯誤 " + Marshal.GetLastWin32Error() + "）。\r\n" +
                "輕量安裝必須和原版放在同一個 NTFS 磁碟，或請改用完整安裝。");
    }

    internal static bool Light(string game) { return File.Exists(Path.Combine(game, SharedIndex)); }

    // A store update may edit shared data in place. Only rehash files whose stamp changed.
    static void CheckShared(string game)
    {
        if (!Light(game)) return;
        foreach (string line in File.ReadLines(Path.Combine(game, SharedIndex)))
        {
            int split = line.IndexOf('\t');
            string name = line.Substring(0, split), digest;
            if (!Original.TryGetValue(name, out digest)) throw new InvalidDataException("共用檔案清單損毀，請備份存檔後另建副本。");
            string path = Path.Combine(game, name);
            if (File.Exists(path) && Stamp(path) == line.Substring(split + 1) || Same(game, name, digest)) continue;
            throw new IOException("與原版共用的檔案已改變。請先備份存檔，再重新建立中文副本。\r\n" + path);
        }
    }

    static bool Inside(string path, string parent)
    {
        return (Path.GetFullPath(path) + "\\").StartsWith(Path.GetFullPath(parent).TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);
    }

    internal static void Install(string game, string patch, string destination, string roaming,
                                 bool importSaves, bool light, Action<int> progress)
    {
        if (Directory.Exists(destination) || File.Exists(destination)) throw new IOException("目標已存在，請換一個位置：\r\n" + destination);
        if (Inside(destination, Path.GetDirectoryName(game.TrimEnd('\\')))) throw new IOException("請選擇原版遊戲目錄以外的位置。");
        CheckOriginal(game);
        foreach (var item in Patch) Verify(patch, item.Key, item.Value);
        if (!light && new DriveInfo(Path.GetPathRoot(Path.GetFullPath(destination))).AvailableFreeSpace < FullSize + 200000000)
            throw new IOException("磁碟空間不足，完整安裝需要 " + (FullSize / 1e9).ToString("0.0") + " GB。");
        string profile = Profile(game, roaming);
        string work = destination + ".tmp-" + Guid.NewGuid().ToString("N");
        Directory.CreateDirectory(work);
        try
        {
            int done = 0;
            var links = new List<string>();
            foreach (var item in Original)
            {
                if (!Patch.ContainsKey(item.Key))
                {
                    string source = Path.Combine(game, item.Key), target = Path.Combine(work, item.Key);
                    if (light && Shareable(item.Key))
                    {
                        Link(source, target);
                        links.Add(item.Key + "\t" + Stamp(target));
                    }
                    else Copy(source, target);
                    Verify(work, item.Key, item.Value);
                }
                progress(++done * 99 / Original.Count);
            }
            foreach (var item in Patch)
            {
                Copy(Path.Combine(patch, item.Key), Path.Combine(work, item.Key));
                Verify(work, item.Key, item.Value);
            }
            if (light) File.WriteAllLines(Path.Combine(work, SharedIndex), links);
            Preferences(game, profile, work, importSaves);
            CheckInstalled(work);
            Directory.Move(work, destination);
        }
        catch
        {
            // Only the uniquely named folder created above belongs to this attempt.
            if (Directory.Exists(work)) Directory.Delete(work, true);
            throw;
        }
        progress(100);
    }

    internal static int Update(string game, string patch)
    {
        Idle();
        CheckCopy(game);
        foreach (var item in Patch) Verify(patch, item.Key, item.Value);
        var names = Patch.Where(item => !Same(game, item.Key, item.Value)).Select(item => item.Key).ToArray();
        string old = Path.Combine(game, Backups, "Patch-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff"));
        var moved = new List<string>();
        try
        {
            foreach (string name in names)
            {
                string target = Path.Combine(game, name), keep = Path.Combine(old, name);
                if (File.Exists(target))
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(keep));
                    File.Move(target, keep);
                }
                moved.Add(name);
                Copy(Path.Combine(patch, name), target);
                Verify(game, name, Patch[name]);
            }
        }
        catch
        {
            foreach (string name in moved)
            {
                string target = Path.Combine(game, name), keep = Path.Combine(old, name);
                if (File.Exists(target)) File.Delete(target);
                if (File.Exists(keep)) File.Move(keep, target);
            }
            throw;
        }
        return names.Length;
    }
}

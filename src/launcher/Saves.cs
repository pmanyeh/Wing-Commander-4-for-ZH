using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

internal static partial class Installation
{
    // Slots 00 to 99. 00000102.WSG is the game's own temporary file during a mission.
    static readonly Regex Slot = new Regex(@"^000000[0-9]{2}\.WSG\z", RegexOptions.IgnoreCase);
    const int IndexSlots = 104, IndexRow = 52, IndexSize = 24 + IndexSlots * IndexRow;

    static int BigEndian(byte[] data, int pos)
    {
        return data[pos] << 24 | data[pos + 1] << 16 | data[pos + 2] << 8 | data[pos + 3];
    }

    static bool Header(byte[] data, int info)
    {
        return data.Length > 28 && Encoding.ASCII.GetString(data, 0, 4) == "FORM" && BigEndian(data, 4) == data.Length - 8 &&
            Encoding.ASCII.GetString(data, 8, 8) == "SAVEINFO" && BigEndian(data, 16) == info && BitConverter.ToInt32(data, 20) == 9;
    }

    static bool ValidSave(byte[] data)
    {
        if (!Header(data, 8)) return false;
        int disc = BitConverter.ToInt32(data, 24), pos = 12;
        bool player = false;
        while (pos + 8 <= data.Length)
        {
            int size = BigEndian(data, pos + 4);
            if (size < 0 || size > data.Length - pos - 8) return false;
            player |= size == 23 && Encoding.ASCII.GetString(data, pos, 4) == "PLYR";
            pos += 8 + size + size % 2;
        }
        return player && pos == data.Length && disc >= 1 && disc <= 6;
    }

    static bool ValidIndex(byte[] data) { return data.Length == IndexSize && Header(data, 4); }

    // Identical to the untouched file that ships with the game.
    internal static byte[] BlankIndex()
    {
        var data = new byte[IndexSize];
        Encoding.ASCII.GetBytes("FORM").CopyTo(data, 0);
        data[6] = (byte)(IndexSize - 8 >> 8);
        data[7] = (byte)(IndexSize - 8 & 255);
        Encoding.ASCII.GetBytes("SAVEINFO").CopyTo(data, 8);
        data[19] = 4;
        data[20] = 9;
        for (int i = 0; i < IndexSlots; ++i)
        {
            data[24 + i * IndexRow] = (byte)i;
            data[24 + i * IndexRow + 7] = 44;
        }
        Encoding.ASCII.GetBytes("Current Mission").CopyTo(data, 24 + 102 * IndexRow + 8);
        return data;
    }

    internal static FileInfo[] SaveFiles(string folder)
    {
        return new DirectoryInfo(folder).GetFiles("*.WSG")
            .Where(f => Slot.IsMatch(f.Name) && f.Length < 1048576 && ValidSave(File.ReadAllBytes(f.FullName)))
            .OrderByDescending(f => f.LastWriteTimeUtc).ThenByDescending(f => f.Name).ToArray();
    }

    internal static FileInfo[] OriginalSaves(string game, string roaming) { return SaveFiles(Profile(game, roaming)); }

    internal static string Title(string folder, FileInfo save)
    {
        int number = Int32.Parse(Path.GetFileNameWithoutExtension(save.Name));
        string name = "", path = Path.Combine(folder, Index);
        var data = File.Exists(path) ? File.ReadAllBytes(path) : new byte[0];
        if (ValidIndex(data))
            name = Encoding.GetEncoding(1252).GetString(data, 24 + number * IndexRow + 8, 44).Split('\0')[0].Trim();
        return name.Length == 0 || name.Any(Char.IsControl) ? "第 " + (number + 1) + " 欄" : name;
    }

    internal static string BackupFolder(string game) { return Path.Combine(game, Backups); }

    internal static string Backup(string game, string file = null)
    {
        Idle();
        CheckCopy(game);
        if (file == null) file = Path.Combine(BackupFolder(game), DateTime.Now.ToString("'WC4-'yyyyMMdd-HHmmss-fff") + ".zip");
        return Archive(game, file);
    }

    static string Archive(string folder, string file)
    {
        var saves = SaveFiles(folder);
        if (saves.Length == 0) throw new IOException("目前沒有可備份的存檔。");
        Directory.CreateDirectory(Path.GetDirectoryName(file));
        string temp = file + "." + Guid.NewGuid().ToString("N");
        try
        {
            using (var zip = ZipFile.Open(temp, ZipArchiveMode.Create))
            {
                foreach (var save in saves) zip.CreateEntryFromFile(save.FullName, save.Name);
                zip.CreateEntryFromFile(Path.Combine(folder, Index), Index);
            }
            if (File.Exists(file)) File.Delete(file);
            File.Move(temp, file);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
        return file;
    }

    // A backup replaces the whole set with its index, so slots and names always match.
    internal static bool Restore(string game, string file, Func<int, bool> confirm)
    {
        Idle();
        CheckCopy(game);
        var files = new Dictionary<string, KeyValuePair<byte[], DateTime>>(StringComparer.OrdinalIgnoreCase);
        using (var zip = ZipFile.OpenRead(file))
            foreach (var entry in zip.Entries)
            {
                string name = entry.FullName;
                bool index = String.Equals(name, Index, StringComparison.OrdinalIgnoreCase);
                if (!index && !Slot.IsMatch(name) || files.ContainsKey(name) || entry.Length > 1048576)
                    throw new InvalidDataException("請選擇啟動器匯出的存檔 ZIP。");
                var data = new byte[entry.Length];
                using (var input = entry.Open())
                {
                    int at = 0, n;
                    while (at < data.Length && (n = input.Read(data, at, data.Length - at)) > 0) at += n;
                    if (at != data.Length) throw new InvalidDataException("存檔 ZIP 不完整。");
                }
                if (!(index ? ValidIndex(data) : ValidSave(data))) throw new InvalidDataException("存檔格式不符：" + name);
                files.Add(name, new KeyValuePair<byte[], DateTime>(data, entry.LastWriteTime.UtcDateTime));
            }
        if (!files.ContainsKey(Index) || files.Count < 2) throw new InvalidDataException("ZIP 裡缺少存檔或存檔名稱索引。");
        if (!confirm(files.Count - 1)) return false;
        if (SaveFiles(game).Length > 0) Backup(game);

        Swap(game, files);
        return true;
    }

    // Replace every manual save and the index, or leave everything as it was.
    static void Swap(string folder, Dictionary<string, KeyValuePair<byte[], DateTime>> files)
    {
        string old = Path.Combine(folder, ".saves-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(old);
        var names = Directory.GetFiles(folder, "*.WSG").Select(Path.GetFileName)
            .Where(n => Slot.IsMatch(n) || String.Equals(n, Index, StringComparison.OrdinalIgnoreCase)).ToArray();
        var moved = new List<string>();
        var written = new List<string>();
        try
        {
            // The extra ending keeps these out of a *.WSG search by the store's cloud client.
            foreach (string name in names) { File.Move(Path.Combine(folder, name), Path.Combine(old, name + ".old")); moved.Add(name); }
            foreach (var item in files)
            {
                string target = Path.Combine(folder, item.Key);
                written.Add(target);
                File.WriteAllBytes(target, item.Value.Key);
                File.SetLastWriteTimeUtc(target, item.Value.Value);
            }
        }
        catch
        {
            foreach (string path in written) if (File.Exists(path)) File.Delete(path);
            foreach (string name in moved) File.Move(Path.Combine(old, name + ".old"), Path.Combine(folder, name));
            Directory.Delete(old);
            throw;
        }
        Directory.Delete(old, true);
    }
}

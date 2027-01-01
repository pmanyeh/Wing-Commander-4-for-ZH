using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

// Updates and repairs the translation files of a copy, and can undo the last time.
// WC4-ZH.version holds the version, the backup of the last update, and the digest of its list.
internal static partial class Installation
{
    const string VersionFile = "WC4-ZH.version", Record = "restore.tsv";

    static string FileDigest(string path)
    {
        if (!File.Exists(path)) return "-";
        using (var input = File.OpenRead(path))
        using (var sha = new SHA256Cng())
            return BitConverter.ToString(sha.ComputeHash(input)).Replace("-", "");
    }

    static string[] ReadStamp(string game)
    {
        string path = Path.Combine(game, VersionFile);
        return File.Exists(path) ? File.ReadAllLines(path).Concat(new[] { "", "", "" }).Take(3).ToArray() : null;
    }

    static void WriteStamp(string folder, string backup, string digest)
    {
        File.WriteAllLines(Path.Combine(folder, VersionFile), new[] { Launcher.Version, backup, digest });
    }

    // Null for copies made before 0.9.0-beta17.
    internal static string CopyVersion(string game)
    {
        var stamp = ReadStamp(game);
        if (stamp == null) return null;
        if (OnlineRelease.Number(stamp[0]) == null) throw new InvalidDataException("副本的版本紀錄損毀，請先備份存檔，再重新建立中文副本。");
        return stamp[0];
    }

    static void CheckNotNewer(string game)
    {
        string version = CopyVersion(game);
        if (version != null && OnlineRelease.Number(version) > OnlineRelease.Number(Launcher.Version))
            throw new InvalidDataException("這個副本是 " + version + "，比啟動器（" + Launcher.Version + "）新。請改用新版的 WC4-ZH.exe。");
    }

    // Files to bring up to date or put back, with their name in the patch. The subtitles are also next to the source movies.
    internal static Dictionary<string, string> Changes(string game, string patch)
    {
        CheckCopy(game);
        CheckNotNewer(game);
        foreach (var item in Patch) Verify(patch, item.Key, item.Value);
        var names = Patch.Keys.ToDictionary(n => n);
        if (Directory.Exists(Path.Combine(game, SourceFolder)))
            foreach (string name in Patch.Keys.Where(n => n.StartsWith(UpscaledFolder + "/")))
                names.Add(SourceFolder + name.Substring(UpscaledFolder.Length), name);
        return names.Where(item => !Same(game, item.Key, Patch[item.Value])).ToDictionary(item => item.Key, item => item.Value);
    }

    internal static int Update(string game, string patch)
    {
        Idle();
        var changes = Changes(game, patch);
        var stamp = ReadStamp(game);
        if (changes.Count == 0)
        {
            // Same files under a new version number. The last update can still be undone.
            if (stamp == null || stamp[0] != Launcher.Version) WriteStamp(game, stamp == null ? "" : stamp[1], stamp == null ? "" : stamp[2]);
            return 0;
        }
        string id = "Patch-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff"), old = Path.Combine(game, Backups, id), work = old + ".new";
        Directory.CreateDirectory(work);
        try
        {
            foreach (var item in changes)
            {
                Copy(Path.Combine(patch, item.Value), Path.Combine(work, item.Key));
                Verify(work, item.Key, Patch[item.Value]);
            }
            var names = changes.Keys.Concat(new[] { VersionFile }).ToArray();
            Directory.CreateDirectory(old);
            string record = Path.Combine(old, Record);
            File.WriteAllLines(record, names.Select(n => n + "\t" + FileDigest(Path.Combine(game, n)) + "\t" + FileDigest(Path.Combine(work, n))));
            WriteStamp(work, id, FileDigest(record));
            SwapPatch(game, work, old, names);
        }
        finally { Directory.Delete(work, true); }
        return changes.Count;
    }

    // Move the named files from work into the game and the present ones to old, or leave everything as it was.
    static void SwapPatch(string game, string work, string old, IEnumerable<string> names)
    {
        var done = new List<string>();
        try
        {
            foreach (string name in names)
            {
                string target = Path.Combine(game, name), keep = Path.Combine(old, name), next = Path.Combine(work, name);
                if (File.Exists(target))
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(keep));
                    File.Move(target, keep);
                }
                done.Add(name);
                if (!File.Exists(next)) continue;
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                File.Move(next, target);
            }
        }
        catch
        {
            foreach (string name in done)
            {
                string target = Path.Combine(game, name), keep = Path.Combine(old, name);
                if (File.Exists(target)) File.Delete(target);
                if (File.Exists(keep)) File.Move(keep, target);
            }
            if (Directory.Exists(old)) Directory.Delete(old, true);
            throw;
        }
    }

    // The backup of the last update, or null.
    internal static string LastUpdate(string game)
    {
        var stamp = ReadStamp(game);
        if (stamp == null || !Regex.IsMatch(stamp[1], @"^Patch-[0-9]{8}-[0-9]{6}-[0-9]{3}\z")) return null;
        string folder = Path.Combine(game, Backups, stamp[1]);
        return File.Exists(Path.Combine(folder, Record)) ? folder : null;
    }

    // Everything is checked before the first file moves. The list may only name translation files.
    internal static void UndoUpdate(string game)
    {
        Idle();
        CheckCopy(game);
        CheckNotNewer(game);
        string old = LastUpdate(game);
        if (old == null) throw new InvalidDataException("找不到上次更新的備份。");
        string record = Path.Combine(old, Record);
        if (FileDigest(record) != ReadStamp(game)[2]) throw new InvalidDataException("還原清單已被更動，不能還原。");
        var allowed = new HashSet<string>(Patch.Keys.Concat(new[] { VersionFile })
            .Concat(Patch.Keys.Where(n => n.StartsWith(UpscaledFolder + "/")).Select(n => SourceFolder + n.Substring(UpscaledFolder.Length))));
        var names = new List<string>();
        string work = old + ".undo";
        if (Directory.Exists(work)) Directory.Delete(work, true);
        Directory.CreateDirectory(work);
        try
        {
            foreach (string line in File.ReadAllLines(record))
            {
                var row = line.Split('\t');
                if (row.Length != 3 || !allowed.Remove(row[0])) throw new InvalidDataException("還原清單的內容不符，不能還原。");
                // The list is written before the new version file, which holds the list's digest.
                if (row[0] != VersionFile && FileDigest(Path.Combine(game, row[0])) != row[2] || FileDigest(Path.Combine(old, row[0])) != row[1])
                    throw new InvalidDataException("更新後檔案又有變動，不能還原：" + row[0]);
                if (row[1] != "-") Copy(Path.Combine(old, row[0]), Path.Combine(work, row[0]));
                names.Add(row[0]);
            }
            if (!names.Contains(VersionFile)) throw new InvalidDataException("還原清單不完整，不能還原。");
            SwapPatch(game, work, work + "ne", names);
        }
        finally { Directory.Delete(work, true); }
        Directory.Delete(work + "ne", true);
    }
}

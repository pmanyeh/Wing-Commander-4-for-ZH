using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

// Copies saves between the Chinese copy and an installed store version, always as a
// whole set and never without a backup. Ported from the WC3 launcher.
internal static partial class Installation
{
    internal sealed class SaveSet
    {
        internal readonly string Folder, Content;
        internal readonly Dictionary<string, KeyValuePair<byte[], DateTime>> Files =
            new Dictionary<string, KeyValuePair<byte[], DateTime>>(StringComparer.OrdinalIgnoreCase);

        internal IEnumerable<string> Slots { get { return Files.Keys.Where(n => n != Index); } }
        internal int Count { get { return Slots.Count(); } }
        internal string Summary
        {
            get { return Count == 0 ? "沒有手動存檔" : String.Format("{0} 筆，最近 {1:yyyy/MM/dd HH:mm}", Count, Slots.Max(n => Files[n].Value).ToLocalTime()); }
        }

        internal SaveSet(string folder)
        {
            Folder = Path.GetFullPath(folder).TrimEnd('\\');
            foreach (var file in new DirectoryInfo(Folder).GetFiles("*.WSG").OrderBy(f => f.Name.ToUpperInvariant(), StringComparer.Ordinal))
            {
                string name = file.Name.ToUpperInvariant();
                if (name != Index && !Slot.IsMatch(name)) continue;
                if (file.Length > 1048576 || (file.Attributes & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException("無法複製 " + file.FullName);
                var data = File.ReadAllBytes(file.FullName);
                if (!(name == Index ? ValidIndex(data) : ValidSave(data))) throw new InvalidDataException("存檔格式不符：" + file.FullName);
                Files.Add(name, new KeyValuePair<byte[], DateTime>(data, file.LastWriteTimeUtc));
            }
            if (Count > 0 && !Files.ContainsKey(Index)) throw new InvalidDataException("缺少存檔名稱索引：" + Path.Combine(Folder, Index));
            // The index alone, without a single save, says nothing about progress.
            Content = Count == 0 ? "" : String.Join("|", Files.Select(f => f.Key + Digest(f.Value.Key)));
        }

        internal string Stamp { get { return Content + "|" + String.Join("|", Files.Select(f => f.Value.Value.Ticks)); } }
        internal int Missing(SaveSet other) { return Slots.Count(n => !other.Files.ContainsKey(n)); }
        internal int Newer(SaveSet other)
        {
            return Slots.Count(n => other.Files.ContainsKey(n) && Files[n].Value > other.Files[n].Value && !Files[n].Key.SequenceEqual(other.Files[n].Key));
        }
    }

    static string Digest(byte[] data) { using (var sha = new SHA256Cng()) return Convert.ToBase64String(sha.ComputeHash(data)); }

    internal sealed class Store
    {
        internal static readonly string[] Names = { "GOG", "Steam" };
        internal readonly string Name, Game, Target;
        readonly string original, roaming, preference;

        static string Preference(string game, string name) { return Path.Combine(BackupFolder(game), "Auto-" + name + ".txt"); }
        internal static bool Auto(string game, string name) { return File.Exists(Preference(game, name)); }
        internal static void Stop(string game, string name) { if (Auto(game, name)) File.Delete(Preference(game, name)); }

        internal Store(string game, string name, GameSources sources, string profile)
        {
            Name = name;
            Game = Path.GetFullPath(game).TrimEnd('\\');
            roaming = profile;
            preference = Preference(Game, name);
            var matches = sources.Items.Where(s => s.Store == name).ToArray();
            if (matches.Length != 1) throw new IOException(matches.Length == 0 ? "找不到 30 週年版。" : "找到多份原版，無法確定存檔位置。");
            original = matches[0].Folder;
            Target = Resolve();
        }

        string Resolve()
        {
            CheckOriginal(original);
            string folder = Path.GetFullPath(Profile(original, roaming)).TrimEnd('\\');
            if (ReadMode(original) == 2 && folder.Equals(original, StringComparison.OrdinalIgnoreCase))
                throw new IOException("請先從 " + Name + " 啟動一次原版，讓它建立存檔資料夾。");
            if (Inside(folder, Game) || Inside(Game, folder)) throw new IOException("中文副本和原版的存檔位置重複。");
            return folder;
        }

        // The preference holds a fingerprint of the last agreed state, never a path to write to.
        string Pin(SaveSet local, SaveSet remote)
        {
            return Digest(Encoding.UTF8.GetBytes(String.Join("\n", Name, Game, original, Target, local.Stamp, remote.Stamp)));
        }

        internal bool Agreed(SaveSet local, SaveSet remote) { return Auto(Game, Name) && File.ReadAllText(preference) == Pin(local, remote); }

        void Remember(SaveSet local, SaveSet remote)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(preference));
            Replace(preference, Encoding.ASCII.GetBytes(Pin(local, remote)));
        }

        internal bool Start(Func<string, bool> confirm)
        {
            SaveSet local = new SaveSet(Game), remote = new SaveSet(Target);
            if (remote.Count > 0 && remote.Content != local.Content) throw new IOException("兩邊的進度不同。請先手動選擇複製方向，再開啟自動複製。");
            if (!confirm("以後正常離開遊戲且有新進度時，自動複製到 " + Name + "？\r\n\r\n從　" + Game + "\r\n到　" + Target +
                "\r\n\r\n只會從中文副本複製過去。如果原版的進度有變動，會暫停自動複製。")) return false;
            Remember(local, remote);
            return true;
        }

        // By hand after a confirmation, or automatically from the state both sides last agreed on (before).
        internal string Transfer(bool export, Func<string, bool> confirm, SaveSet before = null)
        {
            Idle();
            CheckCopy(Game);
            SaveSet local = new SaveSet(Game), remote = new SaveSet(Target);
            SaveSet from = export ? local : remote, to = export ? remote : local;
            int removed = to.Missing(from), newer = to.Newer(from);
            if (before != null)
            {
                if (before.Content == local.Content) return null;
                if (!export || !Agreed(before, remote) || removed > 0 || newer > 0)
                    throw new IOException("兩邊的進度或位置有變動，請到「存檔管理」手動選擇方向。");
            }
            if (from.Count == 0) throw new IOException("來源沒有手動存檔。");
            if (from.Content == to.Content)
            {
                if (Auto(Game, Name)) Remember(local, remote);
                return before != null ? null : "兩邊的進度相同，不需要複製。";
            }
            string direction = export ? "中文副本 → " + Name : Name + " → 中文副本";
            if (before == null && !confirm(direction + "\r\n\r\n來源　" + from.Summary + "\r\n" + from.Folder + "\r\n\r\n目標　" + to.Summary + "\r\n" + to.Folder +
                "\r\n\r\n會用來源取代目標的全部手動存檔。目標原有的存檔會先備份。" +
                (newer > 0 ? "\r\n注意：目標有 " + newer + " 筆比較新的存檔會被取代。" : "") +
                (removed > 0 ? "\r\n注意：只存在於目標的 " + removed + " 筆會被移除。" : "") + "\r\n\r\n要繼續嗎？")) return null;

            // Nothing may have changed while the question was on screen.
            Idle();
            if (Resolve() != Target || new SaveSet(Game).Stamp != local.Stamp || new SaveSet(Target).Stamp != remote.Stamp)
                throw new IOException("存檔或位置剛剛有變動，請重新操作。");
            string backup = to.Count == 0 ? null : Archive(to.Folder, Path.Combine(BackupFolder(Game),
                (export ? Name : "WC4") + "-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff") + ".zip"));
            Swap(to.Folder, from.Files);
            if (new SaveSet(to.Folder).Content != from.Content) throw new IOException("複製後的存檔內容不符，請用備份還原。\r\n" + backup);
            if (Auto(Game, Name)) Remember(new SaveSet(Game), new SaveSet(Target));
            return direction + "，已複製 " + from.Count + " 筆存檔。" + (backup == null ? "" : "\r\n原有存檔已備份到\r\n" + backup);
        }
    }
}

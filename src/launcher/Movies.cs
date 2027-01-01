using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

// The 30th Anniversary Edition carries every movie twice. The copy starts with the
// upscaled set; the source set is added on request. Both use the same file names and
// the same sound, so the subtitles fit either one.
internal static partial class Installation
{
    internal const string UpscaledFolder = "Master_FMVs_Upscaled", SourceFolder = "Master_FMVs_Source";

    internal static bool HasSource(string folder) { return Directory.Exists(Path.Combine(folder, SourceFolder)); }

    internal static bool SourceMovies(string game)
    {
        string path = Get(ReadIni(game, MainIni), "MOVIES", "PATH") ?? "";
        return path.TrimEnd('\\', '/').Equals(SourceFolder, StringComparison.OrdinalIgnoreCase);
    }

    internal static string MovieFolder(string game) { return SourceMovies(game) ? SourceFolder : UpscaledFolder; }

    // The game skips movies that have no file. Without the folder it cannot play at all.
    internal static string[] MissingMovies(string game)
    {
        string folder = MovieFolder(game);
        if (!Directory.Exists(Path.Combine(game, folder)))
            throw new DirectoryNotFoundException("找不到影片資料夾，請到「遊戲設定」改選另一個影片版本。\r\n" + Path.Combine(game, folder));
        return (folder == SourceFolder ? Source : Original).Keys
            .Where(n => n.EndsWith(".mp4") && n.StartsWith(folder + "/") && !File.Exists(Path.Combine(game, n)))
            .Select(n => Path.GetFileName(n)).OrderBy(n => n).ToArray();
    }

    internal static void AddSource(string game, string original, Action<int> progress)
    {
        Idle();
        CheckInstalled(game);
        string destination = Path.Combine(game, SourceFolder), work = destination + ".tmp-" + Guid.NewGuid().ToString("N");
        bool light = Light(game);
        if (Directory.Exists(destination)) throw new IOException("已有原始母帶影片。");
        if (!HasSource(original)) throw new IOException("這份原版沒有原始母帶影片：\r\n" + original);
        if (!light && new DriveInfo(Path.GetPathRoot(Path.GetFullPath(game))).AvailableFreeSpace < SourceSize + 200000000)
            throw new IOException("磁碟空間不足，需要 " + (SourceSize / 1e9).ToString("0.0") + " GB。");
        Directory.CreateDirectory(work);
        var links = new List<string>();
        try
        {
            int done = 0;
            foreach (var item in Source)
            {
                string inside = item.Key.Substring(SourceFolder.Length + 1), target = Path.Combine(work, inside);
                if (Patch.ContainsKey(UpscaledFolder + "/" + inside)) { ++done; continue; }
                if (light && Shareable(inside))
                {
                    Link(Path.Combine(original, item.Key), target);
                    links.Add(item.Key + "\t" + Stamp(target));
                }
                else Copy(Path.Combine(original, item.Key), target);
                Verify(work, inside, item.Value);
                progress(++done * 99 / Source.Count);
            }
            // Subtitles come from the copy, so both sets match even before an update.
            foreach (string name in Patch.Keys.Where(n => n.StartsWith(UpscaledFolder + "/") && File.Exists(Path.Combine(game, n))))
                Copy(Path.Combine(game, name), Path.Combine(work, name.Substring(UpscaledFolder.Length + 1)));
            Directory.Move(work, destination);
            if (light)
                try { WriteIni(game, SharedIndex, ReadIni(game, SharedIndex).TrimEnd() + "\r\n" + String.Join("\r\n", links) + "\r\n"); }
                catch { Directory.Delete(destination, true); throw; }
        }
        finally { if (Directory.Exists(work)) Directory.Delete(work, true); }
        progress(100);
    }

    // Movies with Chinese subtitles, for the viewer.
    internal static List<Clip> Library(string game)
    {
        CheckInstalled(game);
        MissingMovies(game);
        foreach (string file in new[] { "libvlc.dll", "libvlccore.dll" }) Verify(game, file, Original[file]);
        string folder = MovieFolder(game);
        return Patch.Keys.Where(n => n.StartsWith(UpscaledFolder + "/") && n.EndsWith(".en.srt")).OrderBy(n => n)
            .Select(n => new Clip(game, folder + n.Substring(UpscaledFolder.Length)))
            .Where(c => File.Exists(c.Movie) && File.Exists(c.Subtitles)).ToList();
    }
}

using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading;

// Finds, downloads and unpacks the latest full release on GitHub, from the WC3 launcher.
// Only public data is read and nothing about the player is sent. Nothing happens until a button is pressed.
// A release needs the tag v1.2.3 and the asset WC4-ZH-1.2.3-Windows.zip.
internal sealed class OnlineRelease
{
    internal static string Repo = "pmanyeh/Wing-Commander-4-for-ZH", Kit = "WC4-ZH";  // the online check borrows the WC3 release
    internal static string Page { get { return "https://github.com/" + Repo + "/releases/"; } }
    const int Limit = 64 * 1024 * 1024;
    static readonly string[] Hosts = { "github.com", "api.github.com", "release-assets.githubusercontent.com", "objects.githubusercontent.com" };

    internal string Version;
    string digest;
    int size;
    string Name { get { return Kit + "-" + Version + "-Windows"; } }
    internal bool Newer { get { return Number(Version) > Number(Launcher.Version); } }

    [DataContract] class Release
    {
        [DataMember(IsRequired = true)] public string tag_name { get; set; }
        [DataMember(IsRequired = true)] public bool draft { get; set; }
        [DataMember(IsRequired = true)] public bool prerelease { get; set; }
        [DataMember(IsRequired = true)] public Asset[] assets { get; set; }
    }

    [DataContract] class Asset
    {
        [DataMember] public string name { get; set; }
        [DataMember] public string digest { get; set; }
        [DataMember] public long size { get; set; }
    }

    // 1.0.0-beta2 comes before 1.0.0. Null when the text is not a version.
    internal static Version Number(string text)
    {
        var match = Regex.Match(text ?? "", @"^([0-9]{1,5}\.[0-9]{1,5}\.[0-9]{1,5})(?:-beta([0-9]{1,5}))?\z");
        return match.Success ? new Version(match.Groups[1].Value + "." + (match.Groups[2].Success ? match.Groups[2].Value : "99999")) : null;
    }

    internal static OnlineRelease Parse(Stream input)
    {
        Release release;
        try { release = (Release)new DataContractJsonSerializer(typeof(Release)).ReadObject(input); }
        catch (SerializationException) { throw new InvalidDataException("看不懂 GitHub 的回應，請改到發行頁下載。"); }
        if (release == null || release.draft || release.prerelease || release.assets == null ||
            !Regex.IsMatch(release.tag_name ?? "", @"^v[0-9]{1,5}\.[0-9]{1,5}\.[0-9]{1,5}\z"))
            throw new InvalidDataException("找不到格式相符的正式版，請改到發行頁查看。");
        var result = new OnlineRelease { Version = release.tag_name.Substring(1) };
        var zips = release.assets.Where(a => a != null && a.name == result.Name + ".zip").ToArray();
        if (zips.Length != 1 || zips[0].size <= 0 || zips[0].size > Limit || !Regex.IsMatch(zips[0].digest ?? "", @"^sha256:[0-9a-fA-F]{64}\z"))
            throw new InvalidDataException("這次發行沒有 Windows 安裝包或 SHA-256，請改到發行頁查看。");
        result.digest = zips[0].digest.Substring(7);
        result.size = (int)zips[0].size;
        return result;
    }

    // Follow redirects by hand, so every hop stays on GitHub over HTTPS.
    static void Fetch(string url, Stream output, int limit, Action<int> progress)
    {
        ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
        for (int hop = 0; hop < 5; ++hop)
        {
            var uri = new Uri(url);
            if (uri.Scheme != "https" || !uri.IsDefaultPort || !Hosts.Contains(uri.Host)) throw new InvalidDataException("下載位置不在 GitHub，已停止。");
            var request = (HttpWebRequest)WebRequest.Create(uri);
            request.UserAgent = "WC4-ZH/" + Launcher.Version;  // GitHub refuses requests without one
            request.AllowAutoRedirect = false;
            request.Timeout = 15000;
            request.ReadWriteTimeout = 20000;
            using (var response = (HttpWebResponse)request.GetResponse())
            {
                int code = (int)response.StatusCode;
                if (code >= 300 && code < 400 && response.Headers["Location"] != null)
                {
                    url = new Uri(uri, response.Headers["Location"]).AbsoluteUri;
                    continue;
                }
                if (code != 200 || response.ContentLength > limit) throw new InvalidDataException("GitHub 的回應不正常，請稍後再試。");
                using (var input = response.GetResponseStream())
                {
                    var block = new byte[65536];
                    int n, last = -1;
                    while ((n = input.Read(block, 0, block.Length)) > 0)
                    {
                        if (output.Length + n > limit) throw new InvalidDataException("下載的檔案比預期大，已停止。");
                        output.Write(block, 0, n);
                        int percent = (int)(output.Length * 90 / limit);
                        if (progress != null && percent != last) progress(last = percent);
                    }
                }
                return;
            }
        }
        throw new InvalidDataException("GitHub 重新導向太多次，已停止。");
    }

    static void Get(string url, Stream output, int limit, Action<int> progress)
    {
        try { Fetch(url, output, limit, progress); }
        catch (WebException ex)
        {
            var response = ex.Response as HttpWebResponse;
            int code = response == null ? 0 : (int)response.StatusCode;
            throw new IOException(code == 404 ? "GitHub 上還沒有可下載的正式版。" : code == 403 || code == 429 ? "GitHub 暫時限制查詢次數，請一小時後再試。"
                : "無法連線到 GitHub，請檢查網路。\r\n" + ex.Message, ex);
        }
    }

    internal static OnlineRelease Check()
    {
        using (var data = new MemoryStream())
        {
            Get("https://api.github.com/repos/" + Repo + "/releases/latest", data, 2 * 1024 * 1024, null);
            data.Position = 0;
            return Parse(data);
        }
    }

    // Returns the new launcher, in its own folder under parent.
    internal string Download(string parent, Action<int> progress)
    {
        string target = Path.Combine(parent, Name);
        if (Directory.Exists(target) || File.Exists(target)) throw new IOException("這裡已經有新版資料夾，請直接開啟，或選擇其他位置：\r\n" + target);
        string temp = Path.Combine(parent, Kit + "-" + Guid.NewGuid().ToString("N") + ".tmp");
        using (var zip = new FileStream(temp, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 65536, FileOptions.DeleteOnClose))
        {
            Get(Page + "download/v" + Version + "/" + Name + ".zip", zip, size, progress);
            string exe = Extract(zip, parent);
            progress(100);
            return exe;
        }
    }

    static bool Allowed(string name)
    {
        return (name == Kit + ".exe" || name.StartsWith("Patch/", StringComparison.Ordinal) || !name.Contains("/") && (name.EndsWith(".txt") || name.EndsWith(".pdf")))
            && name.Split('/').All(part => part.Length > 0 && !part.EndsWith(".") && !part.EndsWith(" ") && part.IndexOfAny(Path.GetInvalidFileNameChars()) < 0);
    }

    internal string Extract(Stream zip, string parent)
    {
        zip.Position = 0;
        using (var sha = new SHA256Cng())
            if (zip.Length != size || !String.Equals(BitConverter.ToString(sha.ComputeHash(zip)).Replace("-", ""), digest, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("下載不完整，或 SHA-256 不符。檔案已刪除，請再試一次。");
        zip.Position = 0;
        string target = Path.Combine(parent, Name), work = Path.Combine(parent, Kit + "-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(work);
        try
        {
            using (var archive = new ZipArchive(zip, ZipArchiveMode.Read, true))
            {
                if (archive.Entries.Count > 4096 || archive.Entries.Any(e => !Allowed(e.FullName)) || archive.Entries.Sum(e => e.Length) > 2L * Limit)
                    throw new InvalidDataException("安裝包裡有不該出現的檔案，已停止。");
                foreach (var entry in archive.Entries)
                {
                    string file = Path.Combine(work, entry.FullName);
                    Directory.CreateDirectory(Path.GetDirectoryName(file));
                    // CreateNew refuses a name that is listed twice.
                    using (var source = entry.Open())
                    using (var output = new FileStream(file, FileMode.CreateNew, FileAccess.Write))
                    {
                        var block = new byte[65536];
                        int n;
                        while (output.Length <= entry.Length && (n = source.Read(block, 0, block.Length)) > 0) output.Write(block, 0, n);
                        if (output.Length != entry.Length) throw new InvalidDataException("安裝包不完整：" + entry.FullName);
                    }
                }
            }
            string exe = Path.Combine(work, Kit + ".exe");
            if (!File.Exists(exe) || FileVersionInfo.GetVersionInfo(exe).ProductVersion != Version || !File.Exists(Path.Combine(work, @"Patch\dwrap.dll")))
                throw new InvalidDataException("安裝包的版本或內容不符，已停止。");
            // A virus scanner may still hold the new EXE open.
            for (int attempt = 0; ; ++attempt)
                try { Directory.Move(work, target); break; }
                catch (Exception ex)
                {
                    if (attempt == 8 || Directory.Exists(target) || !(ex is IOException || ex is UnauthorizedAccessException)) throw;
                    Thread.Sleep(250);
                }
            return Path.Combine(target, Kit + ".exe");
        }
        finally { if (Directory.Exists(work)) Directory.Delete(work, true); }
    }
}

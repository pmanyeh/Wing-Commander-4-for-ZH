using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using SaveSet = Installation.SaveSet;
using Store = Installation.Store;

// Pages that are built again each time they open. Layout follows the WC3 launcher.
internal sealed partial class Launcher
{
    const string CloudNotice = "雲端同步由 GOG 或 Steam 的用戶端負責，請在那裡確認狀態。";

    ComboBox Picker(Control parent, string name, int x, int y, int w, string[] items, int selected)
    {
        var box = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = name };
        box.Items.AddRange(items);
        box.SetBounds(x, y, w, 32);
        box.SelectedIndex = selected;
        parent.Controls.Add(box);
        return box;
    }

    bool Confirm(string text)
    {
        return MessageBox.Show(this, text, "請確認", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes;
    }

    void Info(string text, string title) { MessageBox.Show(this, text, title, MessageBoxButtons.OK, MessageBoxIcon.Information); }

    // ---- Saves
    void SavePage(Panel page)
    {
        var saves = Installation.SaveFiles(game);
        Caption(page, "中文副本共有 " + saves.Length + " 筆存檔", 0, 66, 340, 30, 18, Gold);
        Command(page, "平台存檔同步", 380, 64, 180, 38, () => Open(navSaves, StorePage), true);
        var list = Rows(page, new ListBox(), "存檔", 112, 150, 30);
        foreach (var save in saves) list.Items.Add(Describe(save));
        if (saves.Length == 0) list.Items.Add("還沒有存檔");
        Caption(page, "備份會把全部手動存檔和名稱存成一個 ZIP，也可以帶到另一台電腦。", 0, 270, 560, 28, 15, Muted);
        Command(page, "立即備份", 0, 304, 173, 42, () => Try("無法備份", () => Info("已備份到\r\n" + Installation.Backup(game), "存檔管理"), null), true).Enabled = saves.Length > 0;
        Command(page, "匯出 ZIP", 185, 304, 173, 42, () => Try("無法匯出", () => {
            using (var dialog = new SaveFileDialog { Filter = "存檔備份 (*.zip)|*.zip", FileName = "WC4-存檔-" + DateTime.Now.ToString("yyyyMMdd-HHmm") + ".zip" })
                if (dialog.ShowDialog(this) == DialogResult.OK) Info("已匯出到\r\n" + Installation.Backup(game, dialog.FileName), "存檔管理");
        }, null)).Enabled = saves.Length > 0;
        Command(page, "開啟備份資料夾", 370, 304, 190, 42, () => Try("無法開啟", () => {
            Directory.CreateDirectory(Installation.BackupFolder(game));
            Process.Start("explorer.exe", "\"" + Installation.BackupFolder(game) + "\"");
        }, null));
        Caption(page, "還原與匯入", 0, 360, 560, 30, 18, Gold);
        Caption(page, "會取代目前全部手動存檔，目前的存檔會先自動備份。設定和原版存檔不變。", 0, 390, 560, 28, 15, Muted);
        Command(page, "還原本機備份", 0, 426, 215, 42, () => RestoreSaves(true));
        Command(page, "匯入存檔 ZIP", 227, 426, 215, 42, () => RestoreSaves(false));
    }

    void RestoreSaves(bool local)
    {
        Try("無法還原", () => {
            using (var dialog = new OpenFileDialog { Filter = "存檔備份 (*.zip)|*.zip", Title = local ? "還原備份" : "匯入存檔",
                InitialDirectory = local && Directory.Exists(Installation.BackupFolder(game)) ? Installation.BackupFolder(game) : "" })
                if (dialog.ShowDialog(this) == DialogResult.OK && Installation.Restore(game, dialog.FileName, count =>
                    Confirm("用這份備份裡的 " + count + " 筆存檔取代目前全部存檔？\r\n" + dialog.FileName)))
                {
                    Fill();
                    Open(navSaves, SavePage);
                    Info("已還原存檔。", "存檔管理");
                }
        }, null);
    }

    void StorePage(Panel page)
    {
        var sources = GameSources.Scan(roaming, found);
        SaveSet local = null;
        string status;
        try { local = new SaveSet(game); status = local.Summary; }
        catch (Exception ex) { status = ex.Message; }
        Caption(page, "中文副本　" + status, 0, 64, 410, 34, 17, Gold);
        Command(page, "返回", 420, 64, 140, 38, () => Open(navSaves, SavePage));
        Caption(page, game, 0, 100, 560, 26, 14, Muted);
        int y = 140;
        foreach (string name in Store.Names)
        {
            StoreRow(page, name, sources, local, y);
            y += 144;
        }
        Caption(page, "整組複製手動存檔，目標原有的存檔會先備份。\r\n" + CloudNotice, 0, 436, 560, 56, 15, Muted);
    }

    void StoreRow(Panel page, string name, GameSources sources, SaveSet local, int y)
    {
        var line = new Panel { BackColor = Line };
        line.SetBounds(0, y, 560, 1);
        page.Controls.Add(line);
        var title = Caption(page, name, 0, y + 8, 560, 30, 18, Gold);
        var path = Caption(page, "", 0, y + 40, 560, 26, 14, Muted);
        bool on = Store.Auto(game, name);
        var auto = Choice<CheckBox>(page, "離開遊戲後自動複製", 340, y + 80, 220);
        auto.Checked = on;
        auto.AutoCheck = false;
        auto.Enabled = on;
        Store store = null;
        try
        {
            store = new Store(game, name, sources, roaming);
            var remote = new SaveSet(store.Target);
            path.Text = store.Target;
            bool paused = on && (local == null || !store.Agreed(local, remote));
            title.Text += "　" + remote.Summary + (paused ? "　自動複製暫停中" : local != null && local.Count > 0 && local.Content == remote.Content ? "　進度相同" : "");
            if (paused) title.ForeColor = Coral;
            auto.Enabled = on || local != null;
            Command(page, "複製到 " + name, 0, y + 76, 156, 40, () => CopySaves(store, true)).Enabled = local != null && local.Count > 0;
            Command(page, "從 " + name + " 匯入", 168, y + 76, 156, 40, () => CopySaves(store, false)).Enabled = local != null && remote.Count > 0;
        }
        catch (Exception ex) { path.Text = ex.Message.Replace("\r\n", " "); }
        auto.Click += delegate {
            Try("無法變更自動複製", () => {
                if (on) Store.Stop(game, name); else store.Start(Confirm);
                Open(navSaves, StorePage);
            }, null);
        };
    }

    void CopySaves(Store store, bool export)
    {
        Try("無法複製存檔", () => {
            string message = store.Transfer(export, Confirm);
            if (message == null) return;
            Fill();
            Open(navSaves, StorePage);
            Info(message + "\r\n\r\n" + CloudNotice, "存檔管理");
        }, null);
    }

    internal static string AfterGame(Process process, SaveSet before, string[] names, string roaming, Func<GameSources> scan)
    {
        process.WaitForExit();
        if (process.ExitCode != 0) return "遊戲沒有正常結束，這次沒有自動複製存檔。";
        if (new SaveSet(before.Folder).Content == before.Content) return "";
        var sources = scan();
        var messages = new List<string>();
        foreach (string name in names)
        {
            try
            {
                string message = new Store(before.Folder, name, sources, roaming).Transfer(true, null, before);
                if (message != null) messages.Add(message);
            }
            catch (Exception ex) { messages.Add(name + "　自動複製暫停。" + ex.Message); }
        }
        return messages.Count == 0 ? "" : String.Join("\r\n\r\n", messages) + "\r\n\r\n" + CloudNotice;
    }

    // ---- Game settings
    void Options(Panel page)
    {
        var state = new Settings(game);
        Caption(page, "影片版本", 0, 68, 140, 32, 18, Gold);
        var films = Picker(page, "影片版本", 148, 69, 410, new[] { "母帶升頻版（Upscaled，預設）", "原始母帶版（Source）" }, state.SourceMovies ? 1 : 0);
        var hint = Caption(page, "", 0, 108, 560, 52, 15, Muted);
        Action explain = delegate {
            hint.Text = films.SelectedIndex == 0 || Installation.HasSource(game) ? "劇情影片與影片鑑賞室共用這個設定。中文字幕兩個版本都有。\r\n切換不影響存檔。"
                : Installation.Light(game) ? "第一次使用會連結原版的原始母帶影片，不佔額外空間。\r\n需要讀取約 11 GB 來驗證，可能要幾分鐘。"
                : "第一次使用會從原版複製影片，請預留 " + (Installation.SourceSize / 1e9).ToString("0.0") + " GB。\r\n複製和驗證可能要幾分鐘。";
        };
        films.SelectedIndexChanged += delegate { explain(); };
        explain();
        Caption(page, "啟動、顯示與聲音", 0, 172, 560, 32, 18, Gold);
        Func<string, int, bool, CheckBox> toggle = (text, y, on) => { var box = Choice<CheckBox>(page, text, 2, y, 550); box.Checked = on; return box; };
        var full = toggle("啟動時使用全螢幕（遊戲中按 Alt＋Enter 切換）", 212, !state.Windowed);
        var ime = toggle("只在遊戲視窗停用輸入法，避免攔截按鍵", 250, state.DisableIme);
        var gui = toggle("平滑放大艦內介面", 288, state.SmoothGui);
        var hud = toggle("平滑放大座艙與儀表", 326, state.SmoothHud);
        var music = toggle("使用增強版音樂播放（libVLC）", 364, state.Music);
        Command(page, "取消", 182, 440, 170, 46, () => Show(navPlay));
        Command(page, "套用設定", 366, 440, 194, 46, () => Try("無法套用設定", () => {
            state.SourceMovies = films.SelectedIndex == 1;
            if (state.SourceMovies && !Installation.HasSource(game) && !AddSource()) return;
            state.Windowed = !full.Checked;
            state.DisableIme = ime.Checked;
            state.SmoothGui = gui.Checked;
            state.SmoothHud = hud.Checked;
            state.Music = music.Checked;
            state.SaveGame();
            Fill();
            Show(navPlay);
        }, null), true);
    }

    bool AddSource()
    {
        bool shared = Installation.Light(game);
        string drive = Path.GetPathRoot(game);
        var source = GameSources.Scan(roaming, found).Items.FirstOrDefault(s => Installation.HasSource(s.Folder) &&
            (!shared || String.Equals(Path.GetPathRoot(s.Folder), drive, StringComparison.OrdinalIgnoreCase)));
        string path = source != null ? source.Folder : Pick("選擇含有原始母帶影片（Master_FMVs_Source）的 30 週年版資料夾");
        if (path == null || !Confirm((shared ? "和這份原版共用原始母帶影片？請勿修改共用的 MP4。" : "從這份原版複製原始母帶影片？") + "\r\n\r\n" + path)) return false;
        Installation.CheckOriginal(path);
        Progress(shared ? "正在連結並驗證原始母帶影片" : "正在複製並驗證原始母帶影片", report => Installation.AddSource(game, path, report), "需要讀取約 11 GB 的影片，可能要幾分鐘。");
        return true;
    }

    void Flight()
    {
        Try("無法開啟飛行設定", () => {
            Installation.CheckInstalled(game);
            using (var dialog = new FlightDialog(new Settings(game))) dialog.ShowDialog(this);
        }, null);
    }

    // ---- Troubleshooting
    internal string Report()
    {
        var text = new StringBuilder("銀河飛將 IV 正體中文版 " + Version).AppendLine().AppendLine("Windows 組建 " + Microsoft.Win32.Registry.GetValue(
            @"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion", "CurrentBuild", "不明"))
            .AppendLine("桌面 " + Screen.FromControl(this).Bounds.Width + " × " + Screen.FromControl(this).Bounds.Height);
        if (problem != null) text.AppendLine(problem);
        if (game != null)
            try
            {
                var state = new Settings(game);
                Func<bool, string> yes = on => on ? "開" : "關";
                text.AppendLine((Installation.Light(game) ? "輕量" : "完整") + "副本　存檔 " + Installation.SaveFiles(game).Length + " 筆")
                    .AppendLine("視窗模式 " + yes(state.Windowed) + "　停用輸入法 " + yes(state.DisableIme) + "　原始母帶版 " + yes(state.SourceMovies))
                    .AppendLine("平滑放大 介面 " + yes(state.SmoothGui) + "、座艙 " + yes(state.SmoothHud) + "　增強版音樂 " + yes(state.Music))
                    .AppendLine("操控裝置 " + (state.Device < 0 ? "無法辨識" : Settings.Devices[state.Device]) + "　搖桿死區 " + state.Stick + "　反轉 Y 軸 " + yes(state.Invert) + "　滾輪油門 " + yes(state.Wheel))
                    .AppendLine(state.Relative ? "滑鼠相對移動　靈敏度 " + state.Sensitivity + "%" : "滑鼠傳統模式　死區 " + state.Mouse + "　行程 " + state.Range + "%");
            }
            catch (Exception ex) { text.AppendLine("無法讀取設定：" + ex.Message); }
        text.AppendLine();
        string log = game == null ? null : Installation.LogFile(game);
        if (log != null && File.Exists(log))
        {
            string[] lines;
            using (var stream = new FileStream(log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (var reader = new StreamReader(stream))
                lines = reader.ReadToEnd().Split('\n').Select(l => l.TrimEnd()).Where(l => l.Length > 0 && l.Trim() != ".").ToArray();
            foreach (string line in lines.Skip(Math.Max(0, lines.Length - 60))) text.AppendLine(line);
        }
        else text.AppendLine("還沒有遊戲日誌。");
        // Folder names can hold a real name.
        string result = text.ToString();
        if (game != null) result = Hide(result, game, "[中文副本]");
        return Hide(Hide(result, root.TrimEnd('\\'), "[啟動器]"), Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "[使用者]");
    }

    static string Hide(string text, string path, string name)
    {
        return System.Text.RegularExpressions.Regex.Replace(text, System.Text.RegularExpressions.Regex.Escape(path), name,
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);
    }

    void Diagnostics(Panel page)
    {
        Caption(page, "診斷報告", 0, 64, 560, 30, 18, Gold);
        Caption(page, "內容有版本、設定值和遊戲日誌末段，不含存檔，也不會上傳。\r\n分享前請再確認沒有個人資訊。", 0, 96, 560, 50, 15, Muted);
        var text = new TextBox { ReadOnly = true, Multiline = true, ScrollBars = ScrollBars.Vertical, BackColor = Rail, ForeColor = Muted,
            BorderStyle = BorderStyle.FixedSingle, Text = Report(), AccessibleName = "診斷報告" };
        text.SetBounds(0, 156, 558, 268);
        page.Controls.Add(text);
        string log = game == null ? null : Installation.LogFile(game);
        Command(page, "開啟原始日誌", 0, 444, 200, 42, () => Process.Start("notepad.exe", "\"" + log + "\"")).Enabled = log != null && File.Exists(log);
        Command(page, "匯出診斷報告", 352, 444, 208, 42, () => Try("無法匯出", () => {
            using (var dialog = new SaveFileDialog { Filter = "文字檔 (*.txt)|*.txt", FileName = "WC4-ZH-診斷報告.txt" })
                if (dialog.ShowDialog(this) == DialogResult.OK) File.WriteAllText(dialog.FileName, text.Text, Encoding.UTF8);
        }, null), true);
    }

    // ---- Updates
    void Updates(Panel page)
    {
        string patch = Path.Combine(root, "Patch");
        Caption(page, "線上更新", 0, 62, 560, 28, 18, Gold);
        var online = Caption(page, "按「檢查更新」才會連線到 GitHub。新版會放在另一個資料夾，\r\n目前的啟動器不會變動。", 0, 90, 560, 46, 15, Muted);
        OnlineRelease latest = null;
        Button download = null;
        Command(page, "檢查更新", 0, 142, 177, 42, async () => {
            if (busy) return;
            busy = true;
            download.Enabled = false;
            online.Text = "正在查詢 GitHub…";
            try
            {
                latest = await Task.Run(() => OnlineRelease.Check());
                download.Enabled = latest.Newer;
                online.Text = "最新正式版 " + latest.Version + "，目前使用 " + Version + "。\r\n" + (latest.Newer ? "按「下載新版」選擇存放位置。" : "不需要更新。");
            }
            catch (Exception ex) { online.Text = ex.Message; }
            finally { busy = false; }
        });
        download = Command(page, "下載新版", 189, 142, 165, 42, () => Try("無法下載新版", () => {
            string parent, exe = null;
            using (var dialog = new FolderBrowserDialog { Description = "選擇新版的存放位置，會在其中建立 " + latest.Version + " 的資料夾。" })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                parent = dialog.SelectedPath;
            }
            Progress("正在下載 " + latest.Version, report => exe = latest.Download(parent, report), "下載後會核對 SHA-256，再解壓縮。");
            download.Enabled = false;
            online.Text = "新版已經下載並通過驗證：\r\n" + exe;
            if (!Confirm("新版已經下載並通過驗證。要關閉目前的啟動器，改開新版嗎？\r\n\r\n" + exe + "\r\n\r\n開啟後，新版會帶您更新中文副本。")) return;
            if (game != null) Remember();
            Process.Start(new ProcessStartInfo(exe) { WorkingDirectory = Path.GetDirectoryName(exe), UseShellExecute = false });
            Close();
        }, null), true);
        download.Enabled = false;
        Command(page, "發行頁 ↗", 366, 142, 194, 42, () => Try("無法開啟瀏覽器", () => Process.Start(OnlineRelease.Page), null));

        Caption(page, "更新或修復中文副本", 0, 200, 560, 28, 18, Gold);
        var status = Caption(page, problem ?? "還沒有選擇中文副本。", 0, 230, 560, 66, 15, Color.White);
        Button apply = null, undo = null;
        string target = game;
        Action check = () => {
            apply.Enabled = undo.Enabled = false;
            if (target == null) return;
            try
            {
                undo.Enabled = Installation.LastUpdate(target) != null;
                string version = Installation.CopyVersion(target);
                int count = Installation.Changes(target, patch).Count;
                status.Text = target + "\r\n" + (version == null ? "沒有版本紀錄的副本" : "副本版本 " + version) +
                    (count == 0 ? "，中文化檔案完整。" : "，有 " + count + " 個中文化檔案需要更新或補回。") +
                    (count == 0 && problem != null ? "\r\n" + problem : "");
                apply.Text = count > 0 ? "更新並使用" : "使用這個副本";
                apply.Enabled = count > 0 || target != game || version != Version || problem != null;
            }
            catch (Exception ex) { status.Text = ex.Message; }
        };
        Command(page, "檢查目前副本", 0, 302, 177, 42, () => Try("無法檢查", () => { target = game; check(); }, null)).Enabled = game != null;
        Command(page, "選擇其他副本", 189, 302, 165, 42, () => {
            string path = Pick("選擇已建立的中文副本（WC4_Enhanced）");
            if (path != null) { target = Path.GetFullPath(path).TrimEnd('\\'); check(); }
        });
        apply = Command(page, "更新並使用", 366, 302, 194, 42, () => Try("無法更新", () => {
            int count = Installation.Changes(target, patch).Count;
            if (count > 0 && !Confirm("把這個副本更新到 " + Version + "，並補回缺少的檔案？\r\n" + target + "\r\n\r\n存檔和設定不會變動，舊檔會保留。" +
                (Installation.CopyVersion(target) == null ? "\r\n\r\n這個副本沒有版本紀錄，請先確認這是比較新的啟動器，以免換回舊版。" : ""))) return;
            Installation.Update(target, patch);
            Use(target);
            if (count > 0) Info("已更新 " + count + " 個檔案，存檔和設定沒有變動。", "更新完成");
        }, check), true);
        Caption(page, "更新後有問題，可以換回更新前的檔案。", 0, 352, 354, 40, 15, Muted);
        undo = Command(page, "還原上次更新", 366, 352, 194, 40, () => Try("無法還原", () => {
            if (!Confirm("把中文化檔案換回上次更新前的狀態？\r\n" + target + "\r\n\r\n存檔和設定不會變動。完成後會關閉啟動器，請改用先前版本的 WC4-ZH.exe。")) return;
            Installation.UndoUpdate(target);
            string version = Installation.CopyVersion(target);
            Info("已還原。請用" + (version == null ? "先前版本" : " " + version + " ") + "的 WC4-ZH.exe 開啟這個副本。", "還原完成");
            Close();
        }, null));
        check();

        Caption(page, "關於", 0, 404, 60, 28, 18, Gold);
        Caption(page, "玩家社群製作，不含遊戲本體。使用 mattwells77 的增強補丁。", 60, 404, 500, 28, 15, Muted);
        Command(page, "字型授權", 0, 444, 177, 42, () => Process.Start("explorer.exe", "\"" + Path.Combine(patch, @"zh-TW\fonts") + "\""));
        Command(page, "增強補丁授權", 189, 444, 165, 42, () => Process.Start("notepad.exe", "\"" + Path.Combine(patch, @"License_Files\wc4enh-MIT.txt") + "\""));
    }
}

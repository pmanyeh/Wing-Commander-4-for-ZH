using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows.Forms;

[assembly: AssemblyTitle("銀河飛將 IV 正體中文版啟動器")]
[assembly: AssemblyProduct("WC4-ZH")]
[assembly: AssemblyVersion("0.9.0.0")]
[assembly: AssemblyFileVersion("0.9.0.0")]
[assembly: AssemblyInformationalVersion(Launcher.Version)]

internal sealed class Launcher : Form
{
    internal const string Version = "0.9.0-beta1";
    static readonly Icon AppIcon = new Icon(typeof(Launcher).Assembly.GetManifestResourceStream("WC4-ZH.ico"), SystemInformation.IconSize);
    static readonly Color Ink = Color.FromArgb(12, 24, 36), Rail = Color.FromArgb(17, 34, 49), Surface = Color.FromArgb(25, 46, 62);
    static readonly Color Aqua = Color.FromArgb(111, 235, 215), Muted = Color.FromArgb(178, 199, 212), Amber = Color.FromArgb(255, 200, 110);

    readonly string root = AppDomain.CurrentDomain.BaseDirectory;
    readonly string roaming = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "wc4w_en");
    readonly string memory;
    string game;
    bool busy, filling;
    GameSources found;

    readonly Dictionary<Button, Panel> pages = new Dictionary<Button, Panel>();
    readonly Button navPlay, navCheats, navSaves, navFiles;
    readonly Label playSaves, playCheats, copyPath, filesNote, target, savesNote;
    readonly Button start, install, change, update, backup, restore, openFolder;
    readonly CheckBox windowed, cheatKeys, invulnerable, noCollisions, import;
    readonly RadioButton light, full;
    readonly ListBox recent = new ListBox(), sources = new ListBox(), saveList = new ListBox();
    string destination;

    Label Caption(Control parent, string text, int x, int y, int w, int h, float size, Color color)
    {
        var label = new Label { Text = text, Font = new Font(Font.FontFamily, size, GraphicsUnit.Pixel), ForeColor = color,
            AutoEllipsis = true, UseMnemonic = false, TextAlign = ContentAlignment.MiddleLeft };
        label.SetBounds(x, y, w, h);
        parent.Controls.Add(label);
        return label;
    }

    Button Command(Control parent, string text, int x, int y, int w, int h, Action action, bool accent = false)
    {
        var button = new Button { Text = text, FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand, UseMnemonic = false,
            BackColor = accent ? Aqua : Surface, ForeColor = accent ? Ink : Color.White,
            Font = new Font(Font.FontFamily, accent ? 18 : 16, accent ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel) };
        button.FlatAppearance.BorderSize = 0;
        button.EnabledChanged += delegate { button.BackColor = !button.Enabled ? Rail : accent ? Aqua : Surface; };
        // Windows draws disabled text almost black on this background.
        button.Paint += (s, e) => {
            if (button.Enabled) return;
            e.Graphics.Clear(Rail);
            TextRenderer.DrawText(e.Graphics, text, button.Font, button.ClientRectangle, Color.FromArgb(115, 143, 159),
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        };
        button.SetBounds(x, y, w, h);
        button.Click += delegate { action(); };
        parent.Controls.Add(button);
        return button;
    }

    T Choice<T>(Control parent, string text, int x, int y, int w) where T : ButtonBase, new()
    {
        var box = new T { Text = text, UseMnemonic = false };
        box.SetBounds(x, y, w, 30);
        parent.Controls.Add(box);
        return box;
    }

    ListBox Rows(Control parent, ListBox box, string name, int y, int h, int row)
    {
        box.AccessibleName = name;
        box.BackColor = Rail;
        box.ForeColor = Color.White;
        box.BorderStyle = BorderStyle.None;
        box.IntegralHeight = false;
        box.DrawMode = DrawMode.OwnerDrawFixed;
        box.ItemHeight = row;
        box.SetBounds(0, y, 560, h);
        box.DrawItem += (s, e) => {
            if (e.Index < 0) return;
            bool on = box != recent && (e.State & DrawItemState.Selected) != 0;
            using (var fill = new SolidBrush(on ? Surface : Rail)) e.Graphics.FillRectangle(fill, e.Bounds);
            if (on) using (var mark = new SolidBrush(Aqua)) e.Graphics.FillRectangle(mark, e.Bounds.X, e.Bounds.Y, 3, e.Bounds.Height);
            const TextFormatFlags flags = TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.PathEllipsis;
            var area = Rectangle.Inflate(e.Bounds, -12, 0);
            var source = box.Items[e.Index] as GameSource;
            if (source == null)
            {
                TextRenderer.DrawText(e.Graphics, box.Items[e.Index].ToString(), Font, area, Color.White, flags);
                return;
            }
            area.Height /= 2;
            TextRenderer.DrawText(e.Graphics, source.Store, Font, area, on ? Aqua : Color.White, flags);
            TextRenderer.DrawText(e.Graphics, source.Summary, Font, area, Muted, flags | TextFormatFlags.Right);
            area.Y += area.Height;
            TextRenderer.DrawText(e.Graphics, source.Folder, Font, area, Muted, flags);
        };
        parent.Controls.Add(box);
        return box;
    }

    Button Page(string name, int y, out Panel page)
    {
        var panel = page = new Panel { Visible = false };
        panel.SetBounds(222, 26, 560, 500);
        Controls.Add(panel);
        Caption(panel, name, 0, 0, 360, 44, 28, Color.White);
        var line = new Panel { BackColor = Color.FromArgb(54, 86, 102) };
        line.SetBounds(0, 54, 560, 1);
        panel.Controls.Add(line);
        Button nav = null;
        nav = Command(this, name, 12, y, 166, 36, () => Show(nav));
        nav.BackColor = Rail;
        nav.Paint += (s, e) => { if (panel.Visible) using (var mark = new SolidBrush(Aqua)) e.Graphics.FillRectangle(mark, 0, 0, 3, nav.Height); };
        pages.Add(nav, panel);
        return nav;
    }

    void Show(Button nav)
    {
        foreach (var item in pages)
        {
            item.Value.Visible = item.Key == nav;
            item.Key.ForeColor = item.Key == nav ? Aqua : Muted;
            item.Key.BackColor = item.Key == nav ? Surface : Rail;
        }
        AcceptButton = nav == navPlay ? start : null;
        if (nav == navFiles && found == null) Search(null);
    }

    internal Launcher(string memoryFolder)
    {
        memory = Path.Combine(memoryFolder, "copy.txt");
        Icon = AppIcon;
        Text = "銀河飛將 IV  ｜  正體中文版";
        Font = new Font("Microsoft JhengHei UI", 16, GraphicsUnit.Pixel);
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        BackColor = Ink;
        ForeColor = Color.White;
        ClientSize = new Size(814, 548);
        DoubleBuffered = true;
        Paint += (s, e) => { using (var brush = new SolidBrush(Rail)) e.Graphics.FillRectangle(brush, 0, 0, 190, ClientSize.Height); };
        Caption(this, "WING COMMANDER", 22, 12, 150, 20, 13, Aqua).BackColor = Rail;
        Caption(this, "銀河飛將 IV", 20, 34, 166, 34, 25, Color.White).BackColor = Rail;
        Caption(this, "正體中文版 " + Version, 22, 70, 166, 22, 13, Muted).BackColor = Rail;

        Panel play, cheats, saves, files, help;
        navPlay = Page("開始遊戲", 116, out play);
        navCheats = Page("密技", 162, out cheats);
        navSaves = Page("存檔管理", 208, out saves);
        navFiles = Page("遊戲檔案", 254, out files);
        Page("操作說明", 300, out help);
        Command(this, "離開啟動器", 12, 498, 166, 36, Close).BackColor = Rail;

        playSaves = Caption(play, "", 0, 70, 560, 28, 17, Aqua);
        Rows(play, recent, "最近的存檔", 102, 150, 30).SelectionMode = SelectionMode.None;
        Caption(play, "有存檔時會先開啟「值勤名冊」。讀取進度後，按右下角的返回鍵繼續。", 0, 258, 560, 28, 15, Muted);
        windowed = Choice<CheckBox>(play, "以視窗模式執行", 2, 296, 550);
        playCheats = Caption(play, "", 0, 332, 560, 28, 15, Muted);
        start = Command(play, "開始遊戲", 0, 376, 560, 56, StartGame, true);
        copyPath = Caption(play, "", 0, 446, 560, 40, 14, Muted);

        cheatKeys = Choice<CheckBox>(cheats, "啟用空戰密技按鍵（只限本次啟動）", 2, 70, 550);
        Caption(cheats, "Ctrl + W", 24, 104, 130, 28, 16, Aqua);
        Caption(cheats, "摧毀目前鎖定的目標，友軍也會被摧毀", 156, 104, 404, 28, 16, Color.White);
        Caption(cheats, "Ctrl + Alt + W", 24, 134, 130, 28, 16, Aqua);
        Caption(cheats, "摧毀附近所有可攻擊的目標", 156, 134, 404, 28, 16, Color.White);
        Caption(cheats, "摧毀任務要保護或奪取的目標，會導致任務失敗。", 24, 166, 536, 28, 15, Amber);
        invulnerable = Choice<CheckBox>(cheats, "無敵", 2, 218, 550);
        Caption(cheats, "座機不會受損。", 24, 246, 536, 26, 15, Muted);
        noCollisions = Choice<CheckBox>(cheats, "關閉碰撞", 2, 284, 550);
        Caption(cheats, "撞上其他船艦或物體時不會受損。", 24, 312, 536, 26, 15, Muted);
        Caption(cheats, "「無敵」和「關閉碰撞」是遊戲內建選項，會保留到取消為止，\r\n飛行中也能按 Alt + O 切換。", 0, 352, 560, 50, 15, Muted);
        Command(cheats, "先備份存檔", 0, 422, 180, 44, BackupSaves);
        Command(cheats, "開始遊戲", 200, 422, 360, 44, StartGame, true);
        cheatKeys.CheckedChanged += delegate { Summary(); };
        invulnerable.CheckedChanged += delegate { SaveCheats(); };
        noCollisions.CheckedChanged += delegate { SaveCheats(); };
        windowed.CheckedChanged += delegate { if (!filling) Try("無法儲存設定", () => { Installation.Idle(); Installation.SetWindowed(game, windowed.Checked); }, Fill); };

        savesNote = Caption(saves, "", 0, 66, 560, 28, 16, Aqua);
        Rows(saves, saveList, "存檔", 100, 262, 30);
        Caption(saves, "還原會以 ZIP 裡的存檔取代目前全部存檔。目前的存檔會先自動備份。", 0, 370, 560, 28, 15, Muted);
        backup = Command(saves, "備份成 ZIP", 0, 410, 180, 44, BackupSaves);
        restore = Command(saves, "從 ZIP 還原", 190, 410, 180, 44, RestoreSaves);
        openFolder = Command(saves, "開啟資料夾", 380, 410, 180, 44, () => Process.Start("explorer.exe", "\"" + game + "\""));

        filesNote = Caption(files, "", 0, 60, 560, 30, 15, Muted);
        Rows(files, sources, "原版遊戲", 94, 128, 62);
        sources.SelectedIndexChanged += delegate { destination = null; Hint(); };
        Command(files, "手動選擇", 0, 230, 130, 36, () => { string path = Pick("選擇原版遊戲資料夾，或其中的 WC4_Enhanced"); if (path != null) Search(path); });
        Command(files, "重新搜尋", 140, 230, 130, 36, () => Search(null));
        light = Choice<RadioButton>(files, "輕量安裝（和原版共用大型檔案）", 2, 276, 300);
        full = Choice<RadioButton>(files, "完整安裝（" + (Installation.FullSize / 1e9).ToString("0.0") + " GB）", 310, 276, 250);
        light.Checked = true;
        light.CheckedChanged += delegate { destination = null; Hint(); };
        import = Choice<CheckBox>(files, "匯入原版的存檔（原版存檔不會變動）", 2, 306, 550);
        import.Checked = true;
        target = Caption(files, "", 0, 340, 430, 44, 14, Muted);
        change = Command(files, "變更位置", 440, 344, 120, 36, () => {
            string path = Pick("選擇放置中文副本的資料夾，會在其中建立 WC4_Enhanced");
            if (path != null) { destination = Path.Combine(path, Installation.Folder); Hint(); }
        });
        install = Command(files, "建立中文副本", 0, 394, 560, 48, Install, true);
        update = Command(files, "更新中文化檔案", 0, 454, 275, 40, UpdateCopy);
        Command(files, "改用其他中文副本", 285, 454, 275, 40, () => {
            string path = Pick("選擇已建立的中文副本（WC4_Enhanced）");
            if (path != null) Try("無法使用這個副本", () => { Installation.CheckCopy(path); Use(path); }, null);
        });

        string[,] topics = {
            { "中文版是獨立副本", "請從這個啟動器開始遊戲。從 GOG 或 Steam 啟動的仍是英文原版，兩邊存檔各自獨立。" },
            { "語言和字幕", "中文取代了英文字幕，所以遊戲內語言請保持 English，字幕保持開啟。語音維持英文。" },
            { "存檔與讀檔", "在艦上開啟主終端機，進入「值勤名冊」。按 M 可以看艦內地圖。" },
            { "飛行設定", "飛行中按 Alt + O 可以調整操控、難度、音效和字幕，按 Alt + J 設定搖桿與滑鼠。" },
            { "移除", "備份存檔後，刪除中文副本資料夾即可。原版不受影響。" },
        };
        for (int i = 0; i < topics.GetLength(0); ++i)
        {
            Caption(help, topics[i, 0], 0, 68 + i * 84, 560, 26, 17, Aqua);
            Caption(help, topics[i, 1], 0, 94 + i * 84, 560, 50, 16, Color.White).TextAlign = ContentAlignment.TopLeft;
        }

        FormClosing += (s, e) => e.Cancel = busy;
        string known = File.Exists(memory) ? File.ReadAllText(memory).Trim() : null;
        string local = Path.Combine(root, Installation.Folder);
        game = known != null && Directory.Exists(known) ? known : Directory.Exists(local) ? local : null;
        string problem = null;
        try { Fill(); }
        catch (Exception ex) { problem = ex.Message; Ready(false); }
        Show(game != null && problem == null ? navPlay : navFiles);
        if (problem != null) Shown += delegate { Warn("中文副本需要處理", problem); };
    }

    void Warn(string title, string text) { MessageBox.Show(this, text, title, MessageBoxButtons.OK, MessageBoxIcon.Warning); }

    void Try(string title, Action action, Action undo)
    {
        if (busy) return;
        try { action(); }
        catch (Exception ex)
        {
            Warn(title, ex.Message);
            if (undo != null) try { undo(); } catch (Exception) { Ready(false); }
        }
    }

    string Pick(string text)
    {
        using (var dialog = new FolderBrowserDialog { Description = text })
        {
            if (dialog.ShowDialog(this) != DialogResult.OK) return null;
            string inner = Path.Combine(dialog.SelectedPath, Installation.Folder);
            return text.StartsWith("選擇放置") || !Directory.Exists(inner) ? dialog.SelectedPath : inner;
        }
    }

    void Use(string path)
    {
        game = Path.GetFullPath(path).TrimEnd('\\');
        Directory.CreateDirectory(Path.GetDirectoryName(memory));
        File.WriteAllText(memory, game);
        Fill();
        Show(navPlay);
    }

    void Ready(bool ready)
    {
        navPlay.Enabled = navCheats.Enabled = navSaves.Enabled = ready;
        update.Enabled = game != null;
    }

    void Fill()
    {
        Ready(false);
        if (game == null) return;
        Installation.CheckInstalled(game);
        filling = true;
        try
        {
            var saves = Installation.SaveFiles(game);
            recent.Items.Clear();
            saveList.Items.Clear();
            foreach (var save in saves)
                saveList.Items.Add(String.Format("{0:yyyy/MM/dd  HH:mm}      {1}", save.LastWriteTime, Installation.Title(game, save)));
            foreach (var item in saveList.Items.Cast<object>().Take(5)) recent.Items.Add(item);
            if (saves.Length == 0) recent.Items.Add("還沒有存檔，開始後會從新遊戲開場");
            playSaves.Text = saves.Length > 5 ? "最近的存檔（共 " + saves.Length + " 筆）" : "存檔  " + saves.Length + " 筆";
            savesNote.Text = "中文副本共有 " + saves.Length + " 筆存檔";
            backup.Enabled = saves.Length > 0;
            windowed.Checked = Installation.Windowed(game);
            var options = new Installation.FlightOptions(game);
            invulnerable.Checked = options.Invulnerable;
            noCollisions.Checked = options.NoCollisions;
            copyPath.Text = (Installation.Light(game) ? "輕量副本  " : "完整副本  ") + game;
        }
        finally { filling = false; }
        Summary();
        Ready(true);
    }

    void Summary()
    {
        var on = new List<string>();
        if (cheatKeys.Checked) on.Add("空戰密技按鍵");
        if (invulnerable.Checked) on.Add("無敵");
        if (noCollisions.Checked) on.Add("關閉碰撞");
        playCheats.Text = on.Count == 0 ? "密技：未啟用" : "密技：" + String.Join("、", on);
        playCheats.ForeColor = on.Count == 0 ? Muted : Amber;
    }

    void SaveCheats()
    {
        if (filling) return;
        Try("無法儲存密技設定", () => {
            Installation.Idle();
            new Installation.FlightOptions(game) { Invulnerable = invulnerable.Checked, NoCollisions = noCollisions.Checked }.Save(game);
            Summary();
        }, Fill);
    }

    void StartGame()
    {
        Try("無法啟動遊戲", () => {
            Installation.Idle();
            Installation.CheckInstalled(game);
            using (Process.Start(new ProcessStartInfo(Path.Combine(game, Installation.Exe), Installation.Arguments(cheatKeys.Checked))
                { WorkingDirectory = game, UseShellExecute = false })) { }
            Close();
        }, null);
    }

    void BackupSaves()
    {
        Try("無法備份", () => {
            using (var dialog = new SaveFileDialog { Filter = "存檔備份 (*.zip)|*.zip", FileName = "WC4-存檔-" + DateTime.Now.ToString("yyyyMMdd-HHmm") + ".zip" })
                if (dialog.ShowDialog(this) == DialogResult.OK)
                    MessageBox.Show(this, "存檔已備份到\r\n" + Installation.Backup(game, dialog.FileName), "備份完成");
        }, null);
    }

    void RestoreSaves()
    {
        Try("無法還原", () => {
            using (var dialog = new OpenFileDialog { Filter = "存檔備份 (*.zip)|*.zip" })
                if (dialog.ShowDialog(this) == DialogResult.OK && Installation.Restore(game, dialog.FileName, count =>
                    MessageBox.Show(this, "要用備份裡的 " + count + " 筆存檔取代目前全部存檔嗎？", "還原存檔",
                        MessageBoxButtons.OKCancel, MessageBoxIcon.Question) == DialogResult.OK)) Fill();
        }, null);
    }

    void Hint()
    {
        var source = sources.SelectedItem as GameSource;
        install.Enabled = change.Enabled = source != null;
        if (source == null) { target.Text = ""; return; }
        string drive = Path.GetPathRoot(source.Folder);
        // A light copy has to live on the same drive as the original.
        if (destination == null)
            destination = !light.Checked || String.Equals(drive, Path.GetPathRoot(root), StringComparison.OrdinalIgnoreCase)
                ? Path.Combine(root, Installation.Folder) : Path.Combine(drive, "WC4-ZH", Installation.Folder);
        target.Text = "將建立在\r\n" + destination;
    }

    async void Search(string manual)
    {
        if (busy) return;
        busy = true;
        filesNote.Text = "正在搜尋 GOG 和 Steam…";
        install.Enabled = false;
        string wanted = manual, problem = null;
        try
        {
            if (manual != null && found != null) wanted = (await Task.Run(() => found.Add(GameSources.Manual, manual))).Folder;
            else found = await Task.Run(() => GameSources.Scan(roaming, found));
        }
        catch (Exception ex) { problem = ex.Message; }
        busy = false;
        if (IsDisposed) return;
        sources.Items.Clear();
        if (found != null) foreach (var item in found.Items) sources.Items.Add(item);
        int index = found == null ? -1 : found.Items.FindIndex(s => s.Folder == wanted);
        if (sources.Items.Count > 0) sources.SelectedIndex = Math.Max(0, index);
        filesNote.Text = sources.Items.Count == 0 ? "找不到 30 週年版。請先安裝，或按「手動選擇」指定資料夾。"
            : "找到 " + sources.Items.Count + " 份原版。中文版會另建副本，不會改動原版。";
        Hint();
        if (problem != null) Warn("無法使用這個資料夾", problem);
    }

    void Install()
    {
        var source = (GameSource)sources.SelectedItem;
        string place = destination;
        bool shared = light.Checked, saves = import.Checked;
        Try("無法建立中文副本", () => {
            Installation.Idle();
            Progress(shared ? "正在建立連結並驗證檔案" : "正在複製並驗證檔案", report =>
                Installation.Install(source.Folder, Path.Combine(root, "Patch"), place, roaming, saves, shared, report));
            Use(place);
        }, null);
    }

    void UpdateCopy()
    {
        Try("無法更新", () => {
            int count = Installation.Update(game, Path.Combine(root, "Patch"));
            Use(game);
            MessageBox.Show(this, count == 0 ? "中文化檔案已是這個版本。" : "已更新 " + count + " 個檔案，存檔和設定沒有變動。", "更新中文化檔案");
        }, null);
    }

    void Progress(string title, Action<Action<int>> work)
    {
        using (var dialog = new Form { Text = Text, FormBorderStyle = FormBorderStyle.FixedDialog, ControlBox = false, ShowInTaskbar = false,
            StartPosition = FormStartPosition.CenterParent, ClientSize = new Size(464, 130), Font = Font, BackColor = Ink })
        {
            Caption(dialog, title, 24, 14, 330, 36, 20, Color.White);
            var percent = Caption(dialog, "0%", 354, 14, 86, 36, 20, Aqua);
            percent.TextAlign = ContentAlignment.MiddleRight;
            var bar = new ProgressBar { Style = ProgressBarStyle.Continuous };
            bar.SetBounds(24, 58, 416, 16);
            dialog.Controls.Add(bar);
            Caption(dialog, "需要讀取約 7 GB 的檔案，可能要幾分鐘。", 24, 84, 416, 28, 15, Muted);
            Task task = null;
            dialog.FormClosing += (s, e) => e.Cancel = !task.IsCompleted;
            dialog.Shown += delegate {
                task = Task.Run(() => work(n => dialog.BeginInvoke(new Action(() => { bar.Value = n; percent.Text = n + "%"; }))));
                task.ContinueWith(t => dialog.Close(), TaskScheduler.FromCurrentSynchronizationContext());
            };
            busy = true;
            try { dialog.ShowDialog(this); }
            finally { busy = false; }
            task.GetAwaiter().GetResult();
        }
    }

    [STAThread]
    static void Main()
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        string data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WC4-ZH");
        try { Application.Run(new Launcher(data)); }
        catch (Exception ex) { MessageBox.Show(ex.Message, "銀河飛將 IV", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
    }
}

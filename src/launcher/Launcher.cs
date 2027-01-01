using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows.Forms;
using SaveSet = Installation.SaveSet;
using Store = Installation.Store;

[assembly: AssemblyTitle("銀河飛將 IV 正體中文版啟動器")]
[assembly: AssemblyProduct("WC4-ZH")]
[assembly: AssemblyVersion("0.9.0.0")]
[assembly: AssemblyFileVersion("0.9.0.0")]
[assembly: AssemblyInformationalVersion(Launcher.Version)]

internal sealed partial class Launcher : Form
{
    internal const string Version = "0.9.0-beta17";
    internal static readonly Icon AppIcon = new Icon(typeof(Launcher).Assembly.GetManifestResourceStream("WC4-ZH.ico"), SystemInformation.IconSize);
    // Wine red and gold, as in the icon. The WC3 launcher is blue and aqua.
    internal static readonly Color Ink = Color.FromArgb(32, 12, 17), Rail = Color.FromArgb(48, 18, 24), Surface = Color.FromArgb(72, 30, 36);
    internal static readonly Color Gold = Color.FromArgb(255, 202, 92), Muted = Color.FromArgb(222, 196, 188), Coral = Color.FromArgb(255, 150, 120), Line = Color.FromArgb(118, 62, 54), Dim = Color.FromArgb(158, 122, 118);

    readonly string root = AppDomain.CurrentDomain.BaseDirectory;
    readonly string roaming = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "wc4w_en");
    readonly string memory;
    string game, problem;
    bool busy;
    GameSources found;

    readonly Dictionary<Button, Panel> pages = new Dictionary<Button, Panel>();
    readonly Button navPlay, navSaves, navFiles, navOptions, navFlight, navGallery, navUpdates;
    readonly Label playSaves, copyPath, installed, filesNote, target;
    readonly Button start, install, change;
    readonly CheckBox cheatKeys, import;
    readonly RadioButton light, full;
    readonly ListBox recent = new ListBox(), sources = new ListBox();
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
            BackColor = accent ? Gold : Surface, ForeColor = accent ? Ink : Color.White,
            Font = new Font(Font.FontFamily, accent ? 18 : 16, accent ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel) };
        button.FlatAppearance.BorderSize = 0;
        button.EnabledChanged += delegate { button.BackColor = !button.Enabled ? Rail : accent ? Gold : Surface; };
        // Windows draws disabled text almost black on this background.
        button.Paint += (s, e) => {
            if (button.Enabled) return;
            e.Graphics.Clear(Rail);
            TextRenderer.DrawText(e.Graphics, text, button.Font, button.ClientRectangle, Dim,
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
            if (on) using (var mark = new SolidBrush(Gold)) e.Graphics.FillRectangle(mark, e.Bounds.X, e.Bounds.Y, 3, e.Bounds.Height);
            const TextFormatFlags flags = TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.PathEllipsis;
            var area = Rectangle.Inflate(e.Bounds, -12, 0);
            var source = box.Items[e.Index] as GameSource;
            if (source == null)
            {
                TextRenderer.DrawText(e.Graphics, box.Items[e.Index].ToString(), Font, area, Color.White, flags);
                return;
            }
            area.Height /= 2;
            TextRenderer.DrawText(e.Graphics, source.Store, Font, area, on ? Gold : Color.White, flags);
            TextRenderer.DrawText(e.Graphics, source.Summary, Font, area, Muted, flags | TextFormatFlags.Right);
            area.Y += area.Height;
            TextRenderer.DrawText(e.Graphics, source.Folder, Font, area, Muted, flags);
        };
        parent.Controls.Add(box);
        return box;
    }

    Button Nav(string name, int y, Action open)
    {
        var nav = Command(this, name, 12, y, 166, 36, open);
        nav.BackColor = Rail;
        nav.EnabledChanged += delegate { nav.BackColor = Rail; };
        return nav;
    }

    Button Page(string name, int y, out Panel page, Action<Panel> build = null)
    {
        var panel = page = new Panel { Visible = false };
        panel.SetBounds(222, 26, 560, 500);
        Controls.Add(panel);
        Caption(panel, name, 0, 0, 360, 44, 28, Color.White);
        var line = new Panel { BackColor = Line };
        line.SetBounds(0, 54, 560, 1);
        panel.Controls.Add(line);
        Button nav = null;
        nav = Nav(name, y, () => { if (build == null) Show(nav); else Try("無法開啟「" + name + "」", () => Open(nav, build), null); });
        nav.Paint += (s, e) => { if (panel.Visible) using (var mark = new SolidBrush(Gold)) e.Graphics.FillRectangle(mark, 0, 0, 3, nav.Height); };
        pages.Add(nav, panel);
        return nav;
    }

    // Build the page first, so an error leaves the current page on screen.
    void Open(Button nav, Action<Panel> build)
    {
        var panel = pages[nav];
        panel.SuspendLayout();
        try
        {
            while (panel.Controls.Count > 2) panel.Controls[2].Dispose(); // keeps the title and its line
            build(panel);
        }
        finally { panel.ResumeLayout(); }
        Show(nav);
    }

    void Show(Button nav)
    {
        foreach (var item in pages)
        {
            item.Value.Visible = item.Key == nav;
            item.Key.ForeColor = item.Key == nav ? Gold : Muted;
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
        Caption(this, "WING COMMANDER", 22, 12, 150, 20, 13, Gold).BackColor = Rail;
        Caption(this, "銀河飛將 IV", 20, 34, 166, 34, 25, Color.White).BackColor = Rail;
        Caption(this, "正體中文版 " + Version, 22, 70, 166, 22, 13, Muted).BackColor = Rail;

        Panel play, files, other;
        navPlay = Page("開始遊戲", 106, out play);
        navSaves = Page("存檔管理", 144, out other, SavePage);
        navFiles = Page("遊戲檔案", 182, out files);
        navOptions = Page("遊戲設定", 228, out other, Options);
        navFlight = Nav("飛行設定", 266, Flight);
        navFlight.ForeColor = Muted;
        navGallery = Page("影片鑑賞室", 312, out other, Gallery);
        Page("操作說明", 350, out other, Manual);
        Page("疑難排解", 396, out other, Diagnostics);
        navUpdates = Page("更新與關於", 434, out other, Updates);
        Nav("離開啟動器", 498, Close).ForeColor = Muted;

        Caption(play, "中文副本已就緒", 380, 6, 180, 32, 15, Gold).TextAlign = ContentAlignment.MiddleRight;
        playSaves = Caption(play, "", 0, 66, 560, 28, 17, Muted);
        Rows(play, recent, "最近的存檔", 98, 90, 30).SelectionMode = SelectionMode.None;
        Caption(play, "有存檔時會先開啟「值勤名冊」。讀取進度後，按右下角的返回鍵繼續。", 0, 192, 560, 28, 15, Muted);
        cheatKeys = Choice<CheckBox>(play, "啟用空戰密技（僅限本次）", 2, 240, 550);
        var keys = Caption(play, "Ctrl + W  摧毀鎖定目標       Ctrl + Alt + W  摧毀附近的目標", 0, 270, 560, 26, 15, Muted);
        var risk = Caption(play, "Ctrl + W 也會摧毀友軍。摧毀任務要保護或奪取的目標，會導致任務失敗。", 0, 294, 560, 26, 14, Muted);
        cheatKeys.CheckedChanged += delegate {
            keys.ForeColor = cheatKeys.Checked ? Gold : Muted;
            risk.ForeColor = cheatKeys.Checked ? Coral : Muted;
        };
        installed = Caption(play, "", 0, 334, 560, 32, 16, Gold);
        start = Command(play, "開始遊戲", 0, 380, 560, 52, StartGame, true);
        copyPath = Caption(play, "", 0, 448, 560, 40, 14, Muted);

        filesNote = Caption(files, "", 0, 60, 560, 30, 15, Muted);
        Rows(files, sources, "原版遊戲", 94, 128, 62);
        sources.SelectedIndexChanged += delegate { destination = null; Hint(); };
        Command(files, "手動選擇", 0, 230, 130, 36, () => { string path = Pick("選擇原版遊戲資料夾，或其中的 WC4_Enhanced"); if (path != null) Search(path); });
        Command(files, "重新搜尋", 140, 230, 130, 36, () => Search(null));
        Command(files, "查看搜尋位置", 280, 230, 150, 36, ShowPaths);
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
        Command(files, "切換中文副本", 0, 454, 275, 40, () => {
            string path = Pick("選擇已建立的中文副本（WC4_Enhanced）");
            if (path != null) Try("無法使用這個副本", () => { Installation.CheckInstalled(path); Use(path); }, null);
        });
        Command(files, "開啟副本資料夾", 285, 454, 275, 40, () => { if (game != null) Process.Start("explorer.exe", "\"" + game + "\""); });

        FormClosing += (s, e) => e.Cancel = busy;
        string known = File.Exists(memory) ? File.ReadAllText(memory).Trim() : null;
        string local = Path.Combine(root, Installation.Folder);
        game = known != null && Directory.Exists(known) ? known : Directory.Exists(local) ? local : null;
        try { Fill(); }
        catch (Exception ex) { problem = ex.Message; Ready(false); }
        if (problem != null) Open(navUpdates, Updates);
        else Show(game != null ? navPlay : navFiles);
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

    // Every version of the launcher reads this, so a new one finds the copy by itself.
    void Remember()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(memory));
        File.WriteAllText(memory, game);
    }

    void Use(string path)
    {
        game = Path.GetFullPath(path).TrimEnd('\\');
        Remember();
        Fill();
        problem = null;
        Show(navPlay);
    }

    void Ready(bool ready)
    {
        navPlay.Enabled = navSaves.Enabled = navOptions.Enabled = navFlight.Enabled = navGallery.Enabled = ready;
    }

    string Describe(FileInfo save)
    {
        return String.Format("{0:yyyy/MM/dd  HH:mm}      {1}", save.LastWriteTime, Installation.Title(game, save));
    }

    void Fill()
    {
        Ready(false);
        if (game == null) return;
        Installation.CheckInstalled(game);
        var saves = Installation.SaveFiles(game);
        recent.Items.Clear();
        foreach (var save in saves.Take(3)) recent.Items.Add(Describe(save));
        if (saves.Length == 0) recent.Items.Add("還沒有存檔，開始後會從新遊戲開場");
        playSaves.Text = "值勤紀錄  /  " + saves.Length + " 筆存檔";
        installed.Text = "";
        copyPath.Text = (Installation.Light(game) ? "輕量副本  " : "完整副本  ") + game;
        Ready(true);
    }

    async void StartGame()
    {
        if (busy) return;
        try
        {
            Installation.Idle();
            Installation.CheckInstalled(game);
            string[] missing = Installation.MissingMovies(game);
            if (missing.Length > 0 && !Confirm("少了 " + missing.Length + " 段影片，遊戲會直接跳過，可能錯過部分劇情：\r\n\r\n"
                + String.Join("、", missing.Take(10)) + (missing.Length > 10 ? "……" : "") + "\r\n\r\n仍要開始遊戲嗎？")) return;
            var names = Store.Names.Where(n => Store.Auto(game, n)).ToArray();
            SaveSet before = null;
            if (names.Length > 0)
                try { before = new SaveSet(game); }
                catch (Exception ex) { Warn("這次不會自動複製存檔", ex.Message); }
            Installation.FixWheel(game);
            using (var process = Process.Start(new ProcessStartInfo(Path.Combine(game, Installation.Exe), Installation.Arguments(cheatKeys.Checked))
                { WorkingDirectory = game, UseShellExecute = false }))
            {
                if (before != null)
                {
                    // Stay in the background until the game ends, then copy the new saves.
                    busy = true;
                    Hide();
                    string report;
                    try { report = await Task.Run(() => AfterGame(process, before, names, roaming, () => GameSources.Scan(roaming, null))); }
                    catch (Exception ex) { report = "自動複製沒有完成。\r\n" + ex.Message; }
                    finally { busy = false; }
                    if (report.Length > 0) MessageBox.Show(report, "存檔管理");
                }
            }
            Close();
        }
        catch (Exception ex) { Warn("無法啟動遊戲", ex.Message); }
    }

    void ShowPaths()
    {
        using (var dialog = new Form { Text = "搜尋位置", Icon = AppIcon, StartPosition = FormStartPosition.CenterParent, ClientSize = new Size(630, 340),
            MinimizeBox = false, BackColor = Ink, Padding = new Padding(18), Font = Font })
        {
            var text = new TextBox { Multiline = true, ReadOnly = true, Dock = DockStyle.Fill, ScrollBars = ScrollBars.Vertical, BackColor = Ink,
                ForeColor = Color.White, BorderStyle = BorderStyle.None };
            text.Text = (game == null ? "" : "使用中的中文副本\r\n" + game + "\r\n\r\n") + (found == null ? "" : String.Join("\r\n\r\n", found.Log));
            text.Select(0, 0);
            dialog.Controls.Add(text);
            dialog.ShowDialog(this);
        }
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
            installed.Text = "安裝完成　" + Installation.Size(place);
        }, null);
    }

    void Progress(string title, Action<Action<int>> work, string note = "需要讀取約 7 GB 的檔案，可能要幾分鐘。")
    {
        using (var dialog = new Form { Text = Text, FormBorderStyle = FormBorderStyle.FixedDialog, ControlBox = false, ShowInTaskbar = false,
            StartPosition = FormStartPosition.CenterParent, ClientSize = new Size(464, 130), Font = Font, BackColor = Ink })
        {
            Caption(dialog, title, 24, 14, 330, 36, 20, Color.White);
            var percent = Caption(dialog, "0%", 354, 14, 86, 36, 20, Gold);
            percent.TextAlign = ContentAlignment.MiddleRight;
            var bar = new ProgressBar { Style = ProgressBarStyle.Continuous };
            bar.SetBounds(24, 58, 416, 16);
            dialog.Controls.Add(bar);
            Caption(dialog, note, 24, 84, 416, 28, 15, Muted);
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

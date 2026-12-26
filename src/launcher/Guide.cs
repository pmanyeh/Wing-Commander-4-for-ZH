using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

internal sealed partial class Launcher
{
    // From the game's reference card, checked against the key table of the enhancement patch.
    static readonly string[] Commands = {
        "航行|A|自動駕駛","航行|N|導航圖","航行|J|跳躍（支援的機型）",
        "航行|= / −|加速／減速","航行|滑鼠滾輪|加速／減速（可在「飛行設定」關閉）","航行|Backspace|油門歸零","航行|\\|油門全開",
        "航行|Tab|按住後燃，放開解除","航行|~|持續後燃，再按解除（不用 Shift）",
        "航行|Caps Lock|按住側滑，放開解除","航行|/|自動側滑，再按解除",
        "航行|方向鍵|俯仰與轉向","航行|Insert / Delete|向左／向右翻滾","航行|Q / W|向左／向右翻滾","航行|Shift|按住加快轉向與翻滾",
        "戰鬥|Space|機砲開火","戰鬥|Enter|發射飛彈","戰鬥|T|切換目標","戰鬥|R|切換目標上的砲塔","戰鬥|L|鎖定或解除鎖定目標",
        "戰鬥|U|鎖定最近的敵機","戰鬥|Y|與目標同速","戰鬥|G|切換機砲","戰鬥|F|全機砲齊射","戰鬥|H|切換一般機砲與特殊武器",
        "戰鬥|M|切換飛彈掛架","戰鬥|]|更換飛彈種類","戰鬥|[|選取或取消飛彈","戰鬥|B|選取全部飛彈（齊射）","戰鬥|E|投放誘餌",
        "戰鬥|Ctrl + S|智慧瞄準開關","戰鬥|Ctrl + A|自動追蹤開關（支援的機型）","戰鬥|Ctrl + G|機砲同步射擊",
        "戰鬥|Ctrl + C|隱形（支援的機型）","戰鬥|Ctrl + E|彈射逃生",
        "通訊|C|通訊顯示幕，依畫面數字選擇對象與指令",
        "通訊|Alt + B|僚機散開攻擊","通訊|Alt + F|僚機重新編隊","通訊|Alt + D|要求僚機回報狀況",
        "通訊|Alt + H|請求僚機支援","通訊|Alt + A|命令僚機攻擊我的目標","通訊|Alt + T|挑釁敵人",
        "儀表|0|切換左側顯示幕","儀表|S|護盾顯示幕","儀表|D|損傷顯示幕，按 ] 選擇優先修復的系統","儀表|P|動力顯示幕／切換系統",
        "儀表|] / [|目前系統動力增加／減少 5%","儀表|Shift + ]|目前系統動力調到 100%","儀表|Shift + [|各系統動力平均分配","儀表|Ctrl + ]|鎖定目前系統的動力",
        "視角|F1 / F2 / F3|前方／左側／右側視角","視角|F4|後方（砲塔）視角","視角|Ctrl + F4|在左側顯示幕顯示後方","視角|F5|追逐視角",
        "視角|F6|物件視角","視角|F8|飛彈視角","視角|F9|受擊視角","視角|F10|將座機對準目標",
        "導航圖|N / P|下一個／上一個導航點","導航圖|[ / ]|拉近／拉遠","導航圖|C|回到中央","導航圖|T|切換目標","導航圖|S / G / B|星空／格線／背景開關","導航圖|Esc|離開導航圖",
        "艦上|Tab / Shift + Tab|切換可互動的位置","艦上|Enter|執行目前的動作","艦上|Esc|略過影片","艦上|M|艦內地圖",
        "其他|Alt + O|飛行選項（操控、難度、聲音、字幕、無敵、關閉碰撞）","其他|Alt + J|搖桿與滑鼠設定","其他|Alt + P|暫停",
        "其他|Alt + M|音樂開關","其他|Alt + S|音效開關","其他|Ctrl + J / M / K|改用搖桿／滑鼠／鍵盤","其他|Ctrl + ← / →|調整亮度","其他|Alt + Enter|切換全螢幕與視窗","其他|Alt + X|離開遊戲",
        "其他|Ctrl + W|摧毀目標（需啟用密技）","其他|Ctrl + Alt + W|摧毀附近的目標（需啟用密技）"
    };

    void Manual(Panel page)
    {
        var query = new TextBox { AccessibleName = "搜尋按鍵或操作" };
        query.SetBounds(0, 72, 236, 32);
        page.Controls.Add(query);
        var category = Picker(page, "操作類別", 345, 71, 212, new[] { "所有快捷鍵" }.Concat(Commands.Select(c => c.Split('|')[0]).Distinct()).ToArray(), 0);
        var table = new ListView { View = View.Details, FullRowSelect = true, HeaderStyle = ColumnHeaderStyle.Nonclickable,
            MultiSelect = false, BackColor = Rail, ForeColor = Color.White, BorderStyle = BorderStyle.None };
        table.Columns.Add("按鍵", 160);
        table.Columns.Add("功能", 373);
        table.SetBounds(0, 246, 558, 172);
        page.Controls.Add(table);
        Action render = delegate {
            table.BeginUpdate();
            table.Items.Clear();
            string filter = query.Text.Trim();
            foreach (var row in Commands)
            {
                var fields = row.Split('|');
                if (category.SelectedIndex > 0 && category.Text != fields[0]) continue;
                if (row.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0) continue;
                table.Items.Add(new ListViewItem(new[] { fields[1], fields[2] }));
            }
            if (table.Items.Count == 0) table.Items.Add("找不到操作");
            table.EndUpdate();
        };
        query.TextChanged += delegate { render(); };
        category.SelectedIndexChanged += delegate { render(); };
        int y = 112;
        foreach (string row in new[] { "~ 0 − = Backspace Tab Caps_Lock /", "Q W E R T Y U P A S D F", "G H J L B N M [ ] Space Enter" })
        {
            int x = 0;
            foreach (string key in row.Split(' '))
            {
                string label = key.Replace('_', ' ');
                int w = key.Length > 1 ? (key.Length > 6 ? 109 : 70) : 40;
                Command(page, label, x, y, w, 34, delegate {
                    category.SelectedIndex = 0;
                    query.Text = "";
                    // One letter would also match every Ctrl, Alt and Tab in the list.
                    table.BeginUpdate();
                    table.Items.Clear();
                    foreach (var fields in Commands.Select(c => c.Split('|')).Where(f =>
                        f[1].Split(new[] { " / ", " + " }, StringSplitOptions.None).Contains(label, StringComparer.OrdinalIgnoreCase)))
                        table.Items.Add(new ListViewItem(new[] { fields[1], fields[0] + "　" + fields[2] }));
                    table.EndUpdate();
                }).ForeColor = Gold;
                x += w + 5;
            }
            y += 41;
        }
        Command(page, "全部顯示", 244, 71, 93, 32, delegate { query.Clear(); category.SelectedIndex = 0; render(); });
        var notes = Caption(page, "讀取進度後，按右下角的返回鍵回到艦上。在艦上開啟主終端機可以存檔。\r\n" +
            "語言請保持 English、字幕保持開啟，中文會取代英文字幕，語音維持原音。\r\n" +
            "從 GOG 或 Steam 啟動的仍是英文原版，兩邊的存檔各自獨立。", 0, 424, 560, 72, 15, Muted);
        notes.AccessibleName = "遊玩提示";
        render();
    }

    void Gallery(Panel page)
    {
        var movies = Installation.Library(game);
        Caption(page, "劇情影片  /  " + movies.Count + " 段  ·  " + (Installation.SourceMovies(game) ? "原始母帶版" : "母帶升頻版"), 0, 64, 560, 30, 18, Gold);
        Caption(page, "依影片編號或中文台詞搜尋。清單包含還沒玩到的分支與結局，小心劇透。", 0, 96, 560, 28, 15, Muted);
        var search = new TextBox { AccessibleName = "搜尋影片編號或中文台詞" };
        search.SetBounds(0, 132, 557, 30);
        page.Controls.Add(search);
        var results = Rows(page, new ListBox(), "中文字幕影片", 174, 262, 26);
        var count = Caption(page, "", 0, 448, 300, 44, 15, Muted);
        Action play = delegate {
            var clip = results.SelectedItem as Clip;
            if (clip != null) using (var screen = new Cinema(clip)) screen.ShowDialog(this);
        };
        var button = Command(page, "播放選定影片", 335, 448, 225, 44, () => Try("無法播放", play, null), true);
        results.DoubleClick += delegate { Try("無法播放", play, null); };
        Action filter = delegate {
            string key = search.Text.Trim();
            results.BeginUpdate();
            results.Items.Clear();
            results.Items.AddRange(movies.Where(m => m.Match(key)).ToArray());
            if (results.Items.Count > 0) results.SelectedIndex = 0;
            results.EndUpdate();
            button.Enabled = results.Items.Count > 0;
            count.Text = "找到 " + results.Items.Count + " 段影片";
        };
        search.TextChanged += delegate { filter(); };
        filter();
    }
}

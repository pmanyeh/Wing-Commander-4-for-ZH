"""Draw the two PDFs for players: the guide and the quick reference card.

python -m pip install --target build/pdflib reportlab pillow fonttools   (once, also needed by build_launcher.py --package)
python tools/build_docs.py

Sources for the card: the key help and the reference card of the game, and for
controllers the presets themselves (tools/controllers.py). Where the presets and
the official controller PDFs disagree, the presets are what the game uses.
"""
from pathlib import Path
import re
import sys

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / "build/pdflib"))

from PIL import Image
from fontTools.ttLib import TTFont as Source
from fontTools.varLib.instancer import instantiateVariableFont
from reportlab.lib.colors import HexColor
from reportlab.lib.utils import ImageReader
from reportlab.pdfbase import pdfmetrics
from reportlab.pdfbase.ttfonts import TTFont
from reportlab.pdfgen.canvas import Canvas

OUT = ROOT / "build/docs"
GUIDE, CARD = OUT / "01_使用說明與新增功能.pdf", OUT / "02_操作速查卡.pdf"
NOTO = Path(r"C:\Windows\Fonts\NotoSansTC-VF.ttf")  # comes with Windows 11, SIL Open Font License
W, H = 595, 842
# The wine red and gold of the launcher, darkened where it has to read on white.
WINE, BRICK, GOLD, BRONZE = "#34101A", "#8E2A2A", "#FFCA5C", "#87560F"
BODY, MUTED, RULE, MIST, WHITE = "#33201F", "#735E59", "#E2D2CB", "#FBF3E8", "#FFFFFF"


def version():
    return re.search(r'Version = "([^"]+)"', (ROOT / "src/launcher/Launcher.cs").read_text("utf8")).group(1)


def fonts():
    for face, weight in (("R", 400), ("B", 700)):
        path = ROOT / f"build/pdflib/NotoSansTC-{weight}.ttf"
        if not path.is_file():
            font = instantiateVariableFont(Source(NOTO), {"wght": weight})
            # Both weights keep one PostScript name, and a PDF would then use one font for both.
            for record in font["name"].names:
                if record.nameID in (4, 6):
                    record.string = f"NotoSansTC-{weight}"
            font.save(path)
        pdfmetrics.registerFont(TTFont(face, str(path)))


class Sheet:
    pages = 4

    def __init__(self, path, title, subject):
        OUT.mkdir(parents=True, exist_ok=True)
        self.path = path
        self.c = Canvas(str(path), pagesize=(W, H), pageCompression=1, invariant=True)
        self.c.setTitle(title)
        self.c.setAuthor("銀河飛將 IV 正體中文化")
        self.c.setSubject(subject)

    def box(self, x, y, w, h, color, line=None, radius=0):
        self.c.setFillColor(HexColor(color))
        if line:
            self.c.setStrokeColor(HexColor(line))
            self.c.setLineWidth(.7)
        self.c.roundRect(x, H - y - h, w, h, radius, fill=1, stroke=1 if line else 0)

    def width(self, value, size, face="R"):
        return pdfmetrics.stringWidth(value, face, size)

    def text(self, x, y, value, size=11, face="R", color=BODY, right=559):
        """Draw one line, and refuse one that would run past its column."""
        missing = [ch for ch in value if ord(ch) not in pdfmetrics.getFont(face).face.charToGlyph]
        if missing or x + self.width(value, size, face) > right + .1:
            raise SystemExit(f"{self.path.name}：放不下或缺字 {missing}：{value}")
        self.c.setFillColor(HexColor(color))
        self.c.setFont(face, size)
        self.c.drawString(x, H - y, value)

    def ends(self, right, y, value, size, face="R", color=BODY):
        self.text(right - self.width(value, size, face), y, value, size, face, color, right)

    def turn(self, number, title):
        if number > 1:
            self.c.showPage()
        self.c.bookmarkPage(str(number))
        self.c.addOutlineEntry(title, str(number))

    def save(self):
        self.c.save()
        print(self.path)


class Guide(Sheet):
    def page(self, number, title, caption):
        self.turn(number, title)
        self.box(0, 0, W, 115, WINE)
        self.box(0, 112, W, 3, GOLD)
        self.c.drawImage(self.badge, 33, H - 93, 72, 72, mask="auto")
        self.text(121, 33, "銀河飛將 IV     /     WING COMMANDER IV     ·     正體中文版", 10, "B", GOLD)
        self.text(120, 69, title, 25, "B", WHITE)
        self.text(121, 94, caption, 10, color="#F3D9C4")
        self.box(36, 794, 523, 1, RULE)
        self.text(36, 815, f"30 週年版    /    WINDOWS     •     {version()}", 9, "B", MUTED)
        self.ends(559, 815, f"{number:02}  /  {self.pages:02}", 9, "B", BRICK)

    def head(self, y, title, tag):
        self.box(36, y, 4, 18, BRICK)
        self.text(48, y + 14, title, 15, "B", WINE)
        self.ends(559, y + 13, tag, 9, "B", BRONZE)

    def step(self, y, number, title, *lines):
        self.box(36, y, 28, 25, WINE)
        self.text(43, y + 17, number, 11, "B", GOLD)
        self.text(78, y + 17, title, 13, "B", WINE)
        for i, line in enumerate(lines):
            self.text(78, y + 40 + i * 18, line)

    def row(self, y, topic, *lines):
        self.box(36, y - 1, 523, .65, RULE)
        self.text(36, y + 20, topic, 11.5, "B", BRICK, 158)
        for i, line in enumerate(lines):
            self.text(164, y + 20 + i * 17, line, 10.8)

    def rows(self, y, *items):
        for topic, *lines in items:
            self.row(y, topic, *lines)
            y += 24 + 17 * len(lines)
        return y

    def note(self, y, title, *lines):
        self.box(36, y, 523, 40 + 17 * len(lines), MIST)
        self.text(50, y + 22, title, 12, "B", BRICK)
        for i, line in enumerate(lines):
            self.text(50, y + 42 + i * 17, line, 10.7, right=545)

    def build(self):
        self.badge = ImageReader(Image.open(ROOT / "src/launcher/WC4-ZH.ico"))
        self.page(1, "安裝與第一次出擊", "第一次玩從這裡開始。已有舊版中文副本，請先看第 4 頁。")
        self.head(143, "開始前，先確認遊戲版本", "PRE-FLIGHT")
        self.text(36, 188, "請先安裝 GOG 或 Steam 的《銀河飛將 IV》30 週年版。舊的 DOS 版和 DVD 版無法使用。")
        self.text(36, 208, "適用 Windows 10、11。輕量安裝請預留 100 MB，完整安裝請預留 7.4 GB。")
        self.box(36, 231, 523, 49, WINE)
        for x, label in ((51, "解壓縮整包"), (188, "選擇原版"), (317, "建立中文副本"), (472, "開始遊戲")):
            self.text(x, 261, label, 12, "B", WHITE)
        for x in (143, 273, 426):
            self.text(x, 261, "→", 14, "B", GOLD)
        self.step(302, "01", "關閉遊戲，將整包解壓縮",
                  "放在原版遊戲以外的新資料夾。WC4-ZH.exe 和 Patch 要在同一層。字型已隨附。",
                  "若 Windows 跳出警告，先確認檔案來源，再按「其他資訊」和「仍要執行」。")
        self.step(388, "02", "到「遊戲檔案」選擇原版",
                  "啟動器會自動尋找 GOG 和 Steam 版。兩版都有時，請點選要使用的那一份。",
                  "找不到時按「手動選擇」，選遊戲安裝目錄或其中的 WC4_Enhanced。")
        self.step(474, "03", "選擇安裝方式，再按「建立中文副本」",
                  "輕量安裝和原版共用大型檔案，必須放在同一個 NTFS 磁碟。完整安裝可以放在",
                  "其他磁碟。兩種都要讀取約 7 GB 來驗證，可能要幾分鐘。需要時可匯入原版存檔。")
        self.step(560, "04", "按「開始遊戲」",
                  "還沒有存檔時，會從新遊戲的開場開始。有存檔時會先開啟「值勤名冊」，",
                  "讀取進度後，按右下角的返回鍵回到艦上。")
        self.note(667, "為什麼還是英文？",
                  "請從 WC4-ZH.exe 啟動。從 GOG 或 Steam 啟動的仍是英文原版。",
                  "遊戲內的語言請保持 English，字幕保持開啟，中文會取代英文字幕，語音維持原音。")

        self.page(2, "除了中文化，還能做什麼？", "從左側選單找功能。部分是遊戲原有的選項，啟動器讓你在起飛前就能調整。")
        self.head(142, "啟動器導覽", "FEATURES")
        y = self.rows(176,
            ("開始遊戲", "查看最近的存檔。想用原版密技，可在啟動前勾選，只對這一次生效。",
             "Ctrl + W 摧毀鎖定的目標，Ctrl + Alt + W 摧毀附近的目標。"),
            ("存檔管理", "把全部手動存檔備份成 ZIP，或和 GOG、Steam 版互相複製。",
             "第一次使用請先看第 4 頁。"),
            ("遊戲檔案", "選擇原版、建立中文副本，或用「切換中文副本」換到另一份進度。"),
            ("遊戲設定", "影片版本、全螢幕、畫面平滑與增強版音樂。預設只在遊戲視窗停用",
             "輸入法，避免按鍵被攔截。遊戲中按 Alt + Enter 可切換全螢幕。"),
            ("飛行設定", "選擇操控裝置，調整滑鼠手感、滾輪油門和通話字幕的底色。"),
            ("影片鑑賞室", "用中文台詞或影片編號，搜尋並重看 245 段劇情影片。",
             "清單包含還沒玩到的分支與結局，小心劇透。"),
            ("操作說明", "依航行、戰鬥、通訊等類別搜尋快捷鍵。列印版請看隨附的速查卡。"))
        self.head(y + 14, "在艦上推進劇情", "ON BOARD")
        self.rows(y + 48,
            ("艦內地圖", "在房間裡按 M。紅點是出任務前必須進行的對話，藍點可以自由選擇。",
             "點選房間就能直接前往。"),
            ("選擇回應", "對話出現兩個選項時，上下移動游標再點選。",
             "選擇會影響同伴的士氣，也可能改變劇情與結局。"),
            ("存檔", "只能在艦上存檔。開啟主終端機，進入「值勤名冊」，最多 100 筆。"))

        self.page(3, "操控、通訊與影片", "先在「飛行設定」選好操控方式，再開始遊戲。完整按鍵請看隨附的操作速查卡。")
        self.head(141, "飛行設定", "CONTROLS")
        y = self.rows(175,
            ("手把與飛行搖桿", "先接好裝置再開遊戲，「操控裝置」選「搖桿／手把」並套用。",
             "搖桿會飄移時，請調高搖桿死區。"),
            ("傳統滑鼠", "游標離中心越遠，轉向越快。回到中心才會停止轉向。",
             "轉向行程越短越靈敏，死區越小越容易微調。"),
            ("相對移動（FPS）", "移動滑鼠才轉向，停手就停，適合慢慢瞄準。",
             "可以調整靈敏度，仍受戰機本身的轉速限制。"),
            ("滑鼠滾輪", "向上加速，向下減速。原版的滾輪沒有作用，中文版已經修正。"),
            ("通話字幕", "調整底色的不透明度，會先顯示預覽。預設 55%。"))
        self.note(y + 10, "手把可以開火，機頭卻不會轉？",
                  "飛行中按 Alt + O，在「操控」選「搖桿」並儲存。按 Alt + J 可以測試軸向與按鍵。")
        y += 86
        self.head(y, "遊戲設定 → 影片版本", "MASTER FMVs")
        y = self.rows(y + 34,
            ("母帶升頻版", "Upscaled，預設。用 AI 增強過的影片，輪廓較銳利。"),
            ("原始母帶版", "Source，未經 AI 升頻的母帶影片。第一次選用時，輕量安裝會和原版",
             "共用影片，不佔額外空間。完整安裝要另外預留 10.7 GB。"))
        self.note(y + 10, "切換影片不必重玩", "兩種影片都有中文字幕，也共用同一份進度。影片鑑賞室會跟著切換。")

        self.page(4, "備份、更新與疑難排解", "還原、匯入和複製都會取代整組存檔。動手前，先看清楚方向。")
        self.head(142, "保護自己的進度", "SAVE DATA")
        y = self.rows(176,
            ("備份", "「立即備份」存在中文副本裡，「匯出 ZIP」可以存到別的地方。",
             "刪除或重建副本之前，請先匯出 ZIP。"),
            ("還原與匯入", "取代目前全部手動存檔，目前的存檔會先自動備份。設定不變。"),
            ("平台存檔同步", "「複製到」會取代 GOG 或 Steam 版的存檔，「從…匯入」會取代中文版的。",
             "被取代的存檔會先備份。請先關閉遊戲，並等平台同步完畢。"))
        self.note(y + 10, "雲端存檔由 GOG 或 Steam 負責",
                  "啟動器只複製這台電腦上的檔案。「離開遊戲後自動複製」預設關閉，",
                  "開啟後，遊戲正常結束而且有新進度時才會複製。")
        y += 104
        self.head(y, "更新中文版", "UPDATE")
        self.text(36, y + 39, "關閉遊戲，把新版解壓縮到新資料夾，執行新的 WC4-ZH.exe，再到「更新與關於」更新。")
        self.text(36, y + 59, "找不到原來的副本時，按「選擇其他副本」，選舊版的 WC4_Enhanced。存檔和設定不會變動。")
        y += 82
        self.head(y, "遇到問題時", "TROUBLESHOOTING")
        self.rows(y + 34,
            ("航向或航速卡住", "可能開了自動側滑或持續後燃。再按一次 / 或 ~ 就能解除。"),
            ("無法降落", "按 C 選擇航艦，再選「請求降落許可」。要在 10,000 公里內。",
             "獲准後按 A 自動降落。"),
            ("被要求識別碼", "通訊選單會出現兩條公式。這是遊戲原有的內容，選哪一條都可以。"),
            ("回報問題", "從「疑難排解」匯出診斷報告，附上任務或場景、操作步驟和截圖。",
             "分享前請先遮住個人資訊。"))
        self.save()


class Card(Sheet):
    LEFT, MIDDLE, GAP, RIGHT = 34, 289, 306, 561

    def page(self, number, name):
        self.turn(number, name)
        self.box(34, 30, 527, 4, WINE)
        self.text(34, 63, "銀河飛將 IV", 21, "B", WINE)
        self.ends(561, 51, f"操作速查卡    {number:02} / {self.pages:02}", 11.5, "B", WINE)
        self.ends(561, 66, "WING COMMANDER IV    /    30 週年版", 8.8, "B", BRICK)
        self.name = name

    def foot(self, text):
        self.box(34, 794, 527, .8, BRICK)
        self.text(34, 811, text, 9, right=470)
        self.ends(561, 811, self.name, 9, "B", BRICK)

    def head(self, y, title, tag):
        self.box(34, y, 527, 23, WINE)
        self.box(34, y, 5, 23, GOLD)
        self.text(45, y + 16, title, 11.5, "B", WHITE)
        self.ends(551, y + 15.5, tag, 9, "B", GOLD)
        return y + 23

    def keys(self, right, y, value):
        """Right-aligned keys. {X} is a key cap, everything else is plain text."""
        parts = [p for p in re.split(r"(\{.+?\})", value) if p]
        size = 9.3
        widths = [max(15, self.width(p[1:-1], size, "B") + 9) + 3 if p[0] == "{" and len(p) > 2 else self.width(p, size) + 3 for p in parts]
        x = start = right - sum(widths) + 3
        for part, wide in zip(parts, widths):
            if part[0] == "{" and len(part) > 2:
                self.box(x, y - 11, wide - 3, 14.5, MIST, "#C9A98C", 1.5)
                inner = part[1:-1]
                self.text(x + (wide - 3 - self.width(inner, size, "B")) / 2, y, inner, size, "B", WINE, right)
            else:
                self.text(x, y, part, size, color=BRONZE, right=right)
            x += wide
        return start

    def table(self, y, left, right, step=19):
        """Two columns of (action, keys)."""
        for x, end, items in ((self.LEFT, self.MIDDLE, left), (self.GAP, self.RIGHT, right)):
            for i, (action, value) in enumerate(items):
                base = y + 14 + i * step
                start = self.keys(end, base, value)
                self.text(x, base, action.lstrip("!"), 10, "B" if action[0] == "!" else "R", BRICK if action[0] == "!" else BODY, start - 4)
                self.box(x, base + 4.6, end - x, .5, RULE)
        return y + step * max(len(left), len(right)) + 12

    def grid(self, y, header, rows, stops):
        for i, cells in enumerate([header, *rows]):
            top = y + i * 18.5
            if i % 2 == 0:
                self.box(34, top, 527, 18.5, MIST if i else "#F3E1CE")
            for j, (stop, cell) in enumerate(zip(stops, cells)):
                face = "B" if i == 0 or j else "R"
                x = stop if j == 0 else stop - self.width(cell, 9.6, face) / 2
                self.text(x, top + 13, cell, 9.6, face, BRICK if i == 0 else BODY)
        return y + 18.5 * (len(rows) + 1)

    def gamepad(self, y):
        c = self.c
        Y = lambda v: H - y - v
        cx = 297
        c.setStrokeColor(HexColor(WINE))
        c.setLineWidth(1.4)
        for side in (-1, 1):  # triggers and bumpers, behind the body
            c.setFillColor(HexColor(BRICK))
            c.roundRect(cx + side * 75 - 15, Y(26), 30, 20, 6, fill=1, stroke=0)
            c.setFillColor(HexColor(WINE))
            c.roundRect(cx + side * 72 - 24, Y(38), 48, 16, 6, fill=1, stroke=0)
            label = "L" if side < 0 else "R"
            self.text(cx + side * 75 - 6, y + 17, label + "T", 9, "B", WHITE)
            self.text(cx + side * 72 - 6, y + 32, label + "B", 9, "B", WHITE)
        p = c.beginPath()
        p.moveTo(cx, Y(38))
        p.curveTo(cx + 40, Y(38), cx + 55, Y(30), cx + 88, Y(33))
        p.curveTo(cx + 112, Y(38), cx + 125, Y(100), cx + 124, Y(140))
        p.curveTo(cx + 122, Y(172), cx + 92, Y(172), cx + 74, Y(146))
        p.curveTo(cx + 60, Y(128), cx + 55, Y(120), cx + 38, Y(120))
        p.lineTo(cx - 38, Y(120))
        p.curveTo(cx - 55, Y(120), cx - 60, Y(128), cx - 74, Y(146))
        p.curveTo(cx - 92, Y(172), cx - 122, Y(172), cx - 124, Y(140))
        p.curveTo(cx - 125, Y(100), cx - 112, Y(38), cx - 88, Y(33))
        p.curveTo(cx - 55, Y(30), cx - 40, Y(38), cx, Y(38))
        c.setFillColor(HexColor("#F6E9DC"))
        c.drawPath(p, fill=1, stroke=1)

        def disc(x, v, r, color, label, size=9):
            c.setFillColor(HexColor(color))
            c.circle(x, Y(v), r, fill=1, stroke=0)
            self.text(x - self.width(label, size, "B") / 2, y + v + size * .36, label, size, "B", WHITE)
        for x, v, label in ((cx - 76, 66, "LS"), (cx + 36, 97, "RS")):
            c.setFillColor(HexColor(WHITE))
            c.circle(x, Y(v), 19, fill=1, stroke=1)
            disc(x, v, 15, WINE, label)
        c.setFillColor(HexColor(WINE))
        c.rect(cx - 53, Y(102), 34, 11, fill=1, stroke=0)
        c.rect(cx - 41.5, Y(113.5), 11, 34, fill=1, stroke=0)
        for dx, dv, color, label in ((0, -17, "#8A6100", "Y"), (17, 0, "#A93226", "B"), (0, 17, "#1E6B3E", "A"), (-17, 0, "#245A92", "X")):
            disc(cx + 76 + dx, 66 + dv, 9, color, label, 9.5)
        for x, label in ((cx - 22, "View"), (cx + 22, "Menu")):
            c.setFillColor(HexColor(WHITE))
            c.circle(x, Y(59), 6, fill=1, stroke=1)
            self.text(x - self.width(label, 7.5, "B") / 2, y + 75, label, 7.5, "B", WINE)
        # Callouts
        c.setLineWidth(.7)
        for v, x, key, what in ((15, cx - 90, "LT", "發射飛彈"), (31, cx - 96, "LB", "按住切換配置"), (66, cx - 95, "LS", "轉向與俯仰"), (97, cx - 53, "十字鍵", "操作顯示幕")):
            self.text(34, y + v + 3.5, key, 10, "B", BRICK)
            self.text(72, y + v + 3.5, what, 10)
            c.setStrokeColor(HexColor(BRONZE))
            c.line(150, Y(v), x, Y(v))
        for v, x, key, what in ((15, cx + 90, "RT", "機砲開火"), (31, cx + 96, "RB", "切換目標"), (66, cx + 103, "ABXY", "戰鬥操作"), (97, cx + 55, "RS", "上下調整油門")):
            self.text(452, y + v + 3.5, key, 10, "B", BRICK)
            self.text(490, y + v + 3.5, what, 10, right=561)
            c.setStrokeColor(HexColor(BRONZE))
            c.line(446, Y(v), x, Y(v))
        for x, name, what in ((34, "按下 LS", "自動駕駛"), (452, "按下 RS", "與目標同速")):
            self.text(x, y + 134, name, 10, "B", BRICK)
            self.text(x, y + 151, what, 10, right=561)
        return y + 176

    def build(self):
        self.page(1, "鍵盤操作")
        y = self.head(84, "鍵盤    ／    飛行", "FLIGHT")
        y = self.table(y, [
            ("壓低／拉起機頭", "{↑}／{↓}"), ("向左／向右轉向", "{←}／{→}"), ("俯仰與轉向（數字鍵盤）", "{8}{2}{4}{6}"),
            ("左下／左上（數字鍵盤）", "{7}／{1}"), ("右下／右上（數字鍵盤）", "{9}／{3}"),
            ("向左／向右翻滾", "{Ins}／{Del} 或 {Q}／{W}"), ("轉向與翻滾加倍", "按住 {Shift}"),
            ("側滑，機頭可自由轉動", "按住 {Caps Lock}"), ("切換自動側滑", "{/}"), ("加速／減速", "{=}／{-}")], [
            ("油門歸零", "{Backspace}"), ("油門全開", "{\\}"), ("與目標同速", "{Y}"), ("後燃器", "按住 {Tab}"),
            ("切換持續後燃", "{~}"), ("自動駕駛／獲准後自動降落", "{A}"), ("跳躍（限支援機型）", "{J}"),
            ("暫停", "{Alt}+{P}"), ("!彈射逃生", "{Ctrl}+{E}"), ("飛行選項", "{Alt}+{O}")], 18.3)
        y = self.head(y, "戰鬥", "COMBAT")
        y = self.table(y, [
            ("切換目標", "{T}"), ("鎖定最近的敵機", "{U}"), ("切換目標上的砲塔", "{R}"), ("鎖定／解除鎖定目標", "{L}"),
            ("智慧瞄準開關（只選敵機）", "{Ctrl}+{S}"), ("切換機砲", "{G}"), ("全機砲齊射", "{F}"),
            ("機砲同步射擊", "{Ctrl}+{G}"), ("一般／特殊武器", "{H}")], [
            ("切換飛彈掛架", "{M}"), ("更換飛彈種類", "{]}"), ("選取／取消飛彈", "{[}"), ("選取全部飛彈（齊射）", "{B}"),
            ("機砲開火", "{Space}"), ("發射飛彈", "{Enter}"), ("投放誘餌", "{E}"),
            ("自動追蹤（限支援機型）", "{Ctrl}+{A}"), ("隱形（限支援機型）", "{Ctrl}+{C}")], 18.3)
        y = self.head(y, "導航圖", "NAV MAP")
        y = self.table(y, [
            ("開啟導航圖", "{N}"), ("下一個／上一個導航點", "{N}／{P}"), ("旋轉地圖", "{↑}{↓}{←}{→}"), ("拉近／拉遠", "{[}／{]}")], [
            ("回到中央", "{C}"), ("切換目標", "{T}"), ("星空／格線／背景開關", "{S}／{G}／{B}"), ("離開", "{Esc}")], 18.3)
        y = self.head(y, "座艙顯示幕", "VIDEO DISPLAY UNITS")
        y = self.table(y, [
            ("切換左側顯示幕", "數字 {0}"), ("護盾", "{S}"), ("通訊", "{C}"), ("損傷", "{D}"),
            ("選擇優先修復的系統（損傷畫面）", "{]}"), ("通訊影像開關", "{Ctrl}+{V}")], [
            ("動力／切換系統", "{P}"), ("目前系統動力增加 5%", "{]}"), ("目前系統動力減少 5%", "{[}"),
            ("目前系統調到 100%", "{Shift}+{]}"), ("各系統平均分配", "{Shift}+{[}"), ("鎖定目前系統的動力", "{Ctrl}+{]}")], 18.3)
        self.foot("「+」表示同時按下。持續後燃和自動側滑再按一次就會解除。")

        self.page(2, "視角、滑鼠與通訊")
        y = self.head(84, "鍵盤    ／    視角", "CAMERA VIEWS")
        y = self.table(y, [
            ("前方", "{F1}"), ("左側／右側／後方", "{F2}{F3}{F4}"), ("在左側顯示幕顯示後方", "{Ctrl}+{F4}"),
            ("追逐視角", "{F5}"), ("物件視角，逐一切換", "{F6}")], [
            ("飛彈視角開關", "{F8}"), ("受擊視角開關", "{F9}"), ("追蹤視角，座機對準目標", "{F10}"),
            ("拉近／拉遠", "{[}／{]}"), ("旋轉物件視角", "{↑}{↓}{←}{→}")])
        y = self.head(y, "滑鼠", "MOUSE")
        y = self.table(y, [
            ("控制飛行或游標", "移動滑鼠"), ("機砲開火／艦上選取", "左鍵"), ("發射飛彈", "左右鍵同時按"), ("加速／減速", "滾輪往上／往下")], [
            ("加速／減速", "按住右鍵往上／下移"), ("向左／向右翻滾", "按住右鍵往左／右移"),
            ("後燃器", "連按右鍵兩下，第二下按住"), ("中鍵與側鍵", "預設無作用，用 Alt + J 指定")])
        y = self.head(y, "在艦上", "ON BOARD")
        self.text(34, y + 17, "把游標移到人物或物件上，畫面下方會顯示可以做什麼。艦內地圖的紅點是必要對話，藍點可自由選擇。", 9.6, color=BRONZE)
        y = self.table(y + 24, [
            ("下一個互動點", "{Tab} 或右鍵"), ("上一個互動點", "{Shift}+{Tab}"), ("執行目前的動作", "{Enter} 或左鍵"), ("艦內地圖", "{M}")], [
            ("略過影片", "{Esc}"), ("選擇回應", "上下移動游標後點選"), ("存檔、讀檔", "主終端機 →「值勤名冊」"), ("讀取進度後回到艦上", "右下角的返回鍵")])
        y = self.head(y, "通訊    ／    僚機指令", "COMMUNICATIONS")
        y = self.table(y, [
            ("開啟通訊並選擇對象", "{C} 再按畫面數字"), ("散開攻擊", "{Alt}+{B}"), ("跟我編隊", "{Alt}+{F}"), ("回報狀況", "{Alt}+{D}")], [
            ("支援我", "{Alt}+{H}"), ("攻擊我的目標", "{Alt}+{A}"), ("挑釁敵人", "{Alt}+{T}"), ("請求降落許可", "{C} 選航艦，再選許可")])
        y = self.head(y, "遊戲與畫面", "GAME INTERFACE")
        y = self.table(y, [
            ("離開遊戲", "{Alt}+{X}"), ("確認／取消離開", "{Y}／{N}"), ("全螢幕／視窗", "{Alt}+{Enter}"),
            ("控制器設定（英文視窗）", "{Alt}+{J}"), ("飛行選項", "{Alt}+{O}")], [
            ("改用搖桿／滑鼠／鍵盤", "{Ctrl}+{J}／{M}／{K}"), ("音樂開關", "{Alt}+{M}"), ("音效開關", "{Alt}+{S}"),
            ("調整亮度", "{Ctrl}+{←}／{→}"), ("摧毀鎖定目標（需啟用密技）", "{Ctrl}+{W}")])
        self.text(34, y + 5, "牽引光束", 10, "B", BRICK)
        self.text(88, y + 5, "回收逃生艙時，在有後砲塔的戰機上按 F4，再按 G 選牽引光束，對準後按住開火鍵。", 10, right=561)
        self.foot("滑鼠以「傳統」模式列出。在「飛行設定」改成「相對移動」後，停手就停止轉向。")

        self.page(3, "Xbox 手把")
        y = self.head(84, "Xbox 手把    ／    飛行配置", "GAMEPAD")
        self.text(34, y + 17, "先在啟動器選「飛行設定」→「操控裝置」→「搖桿／手把」，再按「套用設定」。", 10, "B", BRONZE)
        y = self.gamepad(y + 34)
        y = self.head(y, "一般操作    ／    飛行中", "FLIGHT")
        y = self.table(y, [
            ("機砲開火", "{RT} 或 {A}"), ("發射飛彈", "{LT}"), ("投放誘餌", "{B}"), ("後燃器", "按住 {X}"),
            ("切換飛彈掛架", "{Y}"), ("加速／減速", "右類比 {↑}／{↓}")], [
            ("切換目標", "{RB}"), ("切換左側顯示幕", "{View}"), ("通訊／動力", "十字鍵 {↑}／{↓}"),
            ("顯示幕選項 [ ／ ]", "十字鍵 {←}／{→}"), ("飛行選項", "{Menu}"), ("自動駕駛／獲准後自動降落", "按下 {LS}")], 18.5)
        y = self.head(y, "按住 LB    ／    第二組操作", "HOLD LB")
        y = self.table(y, [
            ("向左／向右翻滾", "{LB}+右類比 {←}／{→}"), ("鎖定／解除鎖定目標", "{LB}+{RB}"), ("切換機砲", "{LB}+{A}"),
            ("機砲同步射擊", "{LB}+{RT}"), ("選取全部飛彈", "{LB}+{Y}")], [
            ("隱形（限支援機型）", "{LB}+{B}"), ("跳躍（限支援機型）", "{LB}+{X}"), ("開啟導航圖", "{LB}+{View}"),
            ("前／後／左／右視角", "{LB}+{↑}{↓}{←}{→}"), ("!彈射逃生", "{LB}+{Menu}")], 18.5)
        self.box(34, y - 2, 527, 23, "#FBE6DF")
        self.text(44, y + 13, "注意", 10, "B", "#A3211B")
        self.text(76, y + 13, "要開飛行選項，請先放開 LB 再按 Menu。按住 LB 時按 Menu 會彈射逃生。", 10, "B", "#A3211B")
        y = self.head(y + 32, "艦上與導航圖", "ON BOARD & NAV MAP")
        y = self.table(y, [
            ("艦上：移動游標／選取", "左類比／{A}"), ("艦上：上一個／下一個互動點", "{LB}／{RB}"), ("艦上：略過影片", "{B}"),
            ("離開遊戲，再確認／取消", "{Menu}，{Y}／{X}")], [
            ("導航圖：拉近／拉遠", "右類比 {↑}／{↓}"), ("導航圖：上一個／下一個導航點", "{LB}／{RB}"),
            ("導航圖：離開", "{B}、{View} 或 {Menu}")], 18.5)
        self.text(34, y + 5, "PlayStation 手把", 10, "B", BRICK)
        self.text(124, y + 5, "A、B、X、Y 依序是 ×、○、□、△。LB、RB、LT、RT 依序是 L1、R1、L2、R2。", 10, right=561)
        self.text(124, y + 21, "View 是 Create（Share），Menu 是 Options。按下觸控板可開啟導航圖。", 10, right=561)
        self.text(124, y + 37, "導航圖裡按 × 切換目標。離開遊戲時，用十字鍵 ← 確認、→ 取消。", 10, right=561)
        self.foot("LS、RS 是左、右類比搖桿，「按下」指垂直按壓。自訂配置請按 Alt + J。")

        self.page(4, "飛行搖桿")
        y = self.head(84, "飛行搖桿    ／    開始前的設定", "FLIGHT STICK") + 10
        for i, (title, text) in enumerate((
                ("選擇裝置", "先接好搖桿再開啟動器。飛行設定 → 操控裝置 → 搖桿／手把 → 套用設定。"),
                ("確認軸向", "遊戲中按 Alt + J，勾選 Enabled，推動搖桿看 Testing 的十字有沒有跟著動。"),
                ("確認飛行模式", "十字會動、飛行卻不能轉向時，按 Alt + O，在「操控」選「搖桿」並儲存。"))):
            self.c.setFillColor(HexColor(BRICK))
            self.c.circle(43, H - y - 8, 8.5, fill=1, stroke=0)
            self.text(40.2, y + 11.5, str(i + 1), 9.5, "B", WHITE)
            self.text(60, y + 12, title, 10.5, "B", WINE)
            self.text(140, y + 12, text, 10, right=561)
            y += 23
        y = self.head(y + 8, "內建配置    ／    飛行按鍵", "BUTTON ASSIGNMENTS")
        self.text(34, y + 16, "數字是遊戲裡的按鍵編號，從 0 起算。搖桿上若從 1 開始標示，請加 1。", 9.6, color=BRONZE)
        y = self.grid(y + 24, ("廠牌與型號", "機砲", "飛彈", "切換目標", "鎖定目標", "飛行選項"), (
            ("Logitech Attack 3、Extreme 3D Pro", "0", "1", "2", "3", "4"),
            ("Thrustmaster T.16000M、PXN 2113 Pro", "0", "1", "2", "3", "4"),
            ("Thrustmaster T.Flight Stick X、Hotas X", "0", "1", "3", "2", "4"),
            ("Logitech X86", "0", "3", "4", "5", "1"),
            ("Thrustmaster SOL-R 1", "23", "25", "34", "38", "28"),
            ("Turtle Beach VelocityOne", "17", "25", "15", "16", "18")), (42, 280, 342, 404, 466, 528))
        y = self.head(y + 14, "內建配置    ／    控制軸", "AXIS ASSIGNMENTS")
        y = self.grid(y, ("廠牌與型號", "轉向", "俯仰", "翻滾", "油門", "視角帽"), (
            ("Logitech Attack 3", "0", "1", "無", "2", "無"),
            ("Extreme 3D Pro、T.Flight Stick X、T.16000M", "0", "1", "2", "3", "0"),
            ("T.Flight Hotas X、PXN 2113 Pro", "0", "1", "3", "2", "0"),
            ("Logitech X86", "0", "1", "4", "按鍵 10／12", "0"),
            ("Thrustmaster SOL-R 1", "0", "1", "5", "2", "0"),
            ("Turtle Beach VelocityOne", "3", "2", "1", "0", "按鍵")), (42, 280, 342, 404, 466, 528))
        for title, text in (
                ("視角帽", "上、下、左、右依序是前方、後方、左側、右側視角。VelocityOne 用按鍵 10、12、13、11。"),
                ("在艦上", "扳機選取，飛彈鍵跳到下一個互動點，表中第三、第四個按鍵是上一個與略過影片。"),
                ("校正", "在 Alt + J 選控制軸，按 Calibrate，推到兩端後按 DONE。放回中央再按 Center。"),
                ("搖桿飄移", "把 Deadzone 調到 9% 以上。離開設定後若畫面全黑，按 Esc 回到遊戲。")):
            y += 18
            self.text(34, y, title, 10, "B", BRICK)
            self.text(92, y, text, 10, right=561)
        y = self.head(y + 14, "傳統雙鍵搖桿    ／    按住第二鍵", "CLASSIC JOYSTICK")
        self.text(34, y + 16, "第二鍵設為「B2 Modifier」時適用。已設成發射飛彈時，請直接按該鍵。", 9.6, color=BRONZE)
        y = self.table(y + 22, [
            ("控制飛行", "移動搖桿"), ("機砲開火", "扳機"), ("發射飛彈", "扳機+{B2}")], [
            ("加速／減速", "按住 {B2} 前推／後拉"), ("向左／向右翻滾", "按住 {B2} 左推／右推"), ("後燃器", "連按 {B2} 兩下，第二下按住")])
        self.foot("依 30 週年版內建的配置檔整理。實際配置以遊戲中的 Alt + J 為準。")
        self.save()


def build():
    fonts()
    Guide(GUIDE, "銀河飛將 IV｜正體中文版使用說明與新增功能", "Windows 30 週年版｜安裝、操作、存檔與疑難排解").build()
    Card(CARD, "銀河飛將 IV｜操作速查卡", "Windows 30 週年版｜鍵盤、滑鼠、手把與飛行搖桿").build()
    return GUIDE, CARD


if __name__ == "__main__":
    build()

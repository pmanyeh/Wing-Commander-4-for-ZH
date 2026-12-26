# 《銀河飛將 IV》P2｜空戰通訊與指令選單

飛行中的通訊字幕、飛行提示與通訊選單已可顯示中文，全遊戲的通訊台詞都已翻譯。

| 內容 | 已譯 | 檔案 |
|---|---:|---|
| 通訊台詞（不重複） | 1,528／1,528 句 | [radio.tsv](../translations/zh-TW/radio.tsv) |
| 指令選單 | 14／14 | [flight_ui.tsv](../translations/zh-TW/flight_ui.tsv) |
| 飛行提示 | 29／29 | 同上 |
| 說話者 | 45 個，常見者 | [radio_names.tsv](../translations/zh-TW/radio_names.tsv) |

第一批 191 句為開場任務；第二批 1,337 句為其他僚機的回應與後續任務。原先的總數 2,188 句混入了影片舊稿等不在飛行中出現的文字，已改正。以下的遊戲內測試只涵蓋第一批。

## 做法

[FlightLayer.cpp](../src/text/FlightLayer.cpp) 攔截遊戲的繪字呼叫，以英文查表，再用粉圓以螢幕解析度繪製。時間、位置與選單操作仍由遊戲控制；查不到譯文或繪製失敗時顯示原文。

- 通訊字幕改用深藍底白字，並還原原本綠色面板下的畫面。
- 艾克修斯的太空基地要求識別時，選單會出現 `F[n,m]+G[n,m]` 與 `f[X,Y]+g[X,Y]`。這是原版內容，譯成「識別碼」並保留公式；任務腳本對兩個答案的處理相同，都准許降落。
- 選單沿用座艙的原色與反白色，由遊戲當下的調色盤取得。
- 飛行提示以 `Wc4misc.tre` 為準，它會取代 `Language.tre` 的舊版。
- 通訊的字級、描邊與顏色在 [typography.json](../config/typography.json) 的 `radio`、`comm_menu` 與 `radioPanel`。

```powershell
python tools/flight.py "<安裝目錄>\WC4_Enhanced"          # 核對原文、缺字與進度
python tools/flight.py "<安裝目錄>\WC4_Enhanced" --left   # 列出未譯台詞
python tools/build_patch.py
```

在 `wc4w_en.ini` 設定 `[DEBUG] FLIGHT=1`，遊戲會把遇到的未譯台詞記在 `wc4w_en.log`。

## 遊戲內測試

在遊戲副本中跑過數次開場任務，從虛擬空戰打到海盜來襲，視窗為 3840×2054 與 1208×995：

- 通訊字幕、「無法使用自動駕駛」提示，以及兩層通訊選單都以中文顯示，反白正確。
- 下達「回報狀況」後，「狂人」以中文回應。
- 最後一次測試沒有遇到未譯台詞，也沒有當機。

未實測：海盜喊話的中文畫面（修正後未再截到）、抵達藍點站後的劇情，以及藍色與紅色座艙的選單顏色。

座艙的其他文字（武器、目標、導航圖、`Virtual Combat Mode`）仍是英文，不在這一批。

## 通訊影片的解析度

飛行中的通訊影片不是高畫質版，而是 1990 年代的原片，實際只有 **128×108**，由遊戲放大顯示。

補丁會先找 `Master_FMVs_Upscaled\inflight\` 裡的高畫質影片，但 Steam 與 GOG 版都沒有附這個資料夾，因此退回 `MOVIES1.TRE`～`MOVIES6.TRE` 的原片，共 948 段。

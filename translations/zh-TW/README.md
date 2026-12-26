# 《銀河飛將 IV》正體中文翻譯規範

沿用[三代的翻譯規範](https://github.com/pmanyeh/Wing-Commander-3-for-ZH/blob/main/translations/zh-TW/README.md)，讓系列譯名與體例一致。

## 譯名

依序採用[一代正體中文版對照表](https://github.com/lightgreentw/wc1_CHT)、三代譯名、四代新譯。結果記在[譯名表](glossary.tsv)，標「暫譯」者尚待校定。軍階與身分以四代原文為準，三代譯名表的「用法」欄可能是三代當時的職務。

飛官呼號一律加全形引號「」，標點、軍階留在引號外。真名、姓氏與艦名不加。

## 影片字幕

- 存成 UTF-8 的 `subtitles/<影片名>.zh-TW.srt`，檔名用小寫。
- 每則最多兩行，每行最多 24 字，每秒最多 8 字（不計標點）。
- 開始時間沿用英文檔。原檔是由每秒 15 格的遊戲資料轉成，合併字幕時保留第一則的開始時間。原檔與配音對不上時可以改，並把新的開始時間記在 [retimed.tsv](retimed.tsv)。
- 原檔的空白字幕只用來清除畫面，中文檔不保留。

`python tools/movie_test.py "<WC4_Enhanced>" <影片名> --check-only` 會檢查以上規則、時間重疊與字型缺字。

## 對話選項

[choices.tsv](choices.tsv) 依編號與分支收錄。選項是布萊爾的內心想法，譯文要短，並與選擇後說出口的台詞相符。遊戲以英文原文查表，相同的原文只能有一種譯文；未收錄的選項維持英文。

`python tools/choices.py "<WC4_Enhanced>"` 會核對原文、檢查缺字並列出未譯項目。

## 空戰通訊

- [radio.tsv](radio.tsv)：台詞，依資源編號與句序收錄。原文開頭的 `*名稱:` 不必譯。遊戲以英文原文查表，相同的原文只能有一種譯文。
- [flight_ui.tsv](flight_ui.tsv)：指令選單與飛行提示。
- [radio_names.tsv](radio_names.tsv)：說話者。未收錄的名稱維持英文。
- [gui.tsv](gui.tsv)：任務之間的介面、導航圖與座艙文字，依類別收錄。值與數字由遊戲填入，只譯標籤與名稱。原文結尾的 `()` 表示機砲，用來區分同名的飛彈。「目標」是座艙右下角鎖定目標的名稱，原文來自 `SPECIAL1.TRE`～`SPECIAL6.TRE`，`Undergrnd`、`Missle` 等縮寫與錯字照原文保留；飛行員與戰機已收錄在其他類別，不重複列出。敵方王牌的名稱後面會加上 `ACE`，由工具自動加上「王牌」。「動力」是動力分配顯示幕圖片裡的 E、W、S、D，每項只能譯成一個字。
- [controllers.tsv](controllers.tsv)：遊戲中按 Alt+J 開啟的控制器設定視窗，依資源編號或原文收錄。
- [pliers.tsv](pliers.tsv)：「老虎鉗」的戰機與武器解說。遊戲沒有用到，僅供參考。

一句話常拆成數則連續顯示，每則各自要能讀懂，語序可跨則調整。

`python tools/flight.py "<WC4_Enhanced>"` 會核對原文、檢查缺字並顯示進度；加 `--left` 列出未譯台詞。

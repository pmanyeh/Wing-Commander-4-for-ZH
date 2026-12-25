# 《銀河飛將 IV》P1｜開場字幕試作

`SC_0010A` 全片 8 分 47 秒，從太空伏擊、大議會演說到酒吧。[中文 SRT](../translations/zh-TW/subtitles/sc_0010a.zh-TW.srt) 共 84 則。

測試片以 Upscaled 母帶合成 jf open 粉圓 2.1，48 px 白字、3 px 黑邊，與三代相同。影片重新編碼，原音直接複製。成品在本機的 `build/p1/sc_0010a.zh-TW.mp4`，含遊戲畫面，不入庫。

- 英文第 37、38 則（03:25.200 與 03:29.200）合併為一則。原檔的後一則只顯示 0.13 秒。
- 字幕規則與缺字檢查通過，並抽看八個畫面。**未聽原音逐句校對**，語氣與斷句需看片確認。
- 這支影片驗證譯文與字型外觀，不代表遊戲內的顯示效果。

需要 Python 3.12，套件裝在 `references/pylib`：

```powershell
python -m pip install --target references/pylib imageio-ffmpeg fonttools
python tools/movie_test.py "<安裝目錄>\WC4_Enhanced" sc_0010a
```

## 開場到離開酒吧

字幕增至 `SC_0010A`～`F` 六段。影片依兩個選項的走法合成，都剪在戰機鏡頭之前，並通過全片解碼；同樣未聽原音校對。

| 本機成品（`build/p1/`） | 內容 | 長度 |
|---|---|---:|
| `opening-to-bar-exit_A.zh-TW.mp4` | A → B 幫老兵 → D → F 插手鬥毆 | 12:58 |
| `bar_B.zh-TW.mp4` | C 拒絕老兵 → D → E 不插手 | 3:38 |

`SC_0010E` 的 01:29.8 一則與下一則合併。

## 遊戲內測試

在隔離副本 `build/game/WC4_Enhanced`（Steam 版複製，原安裝目錄未改動）以中文 SRT 取代 `sc_0010a.en.srt` 等檔，用 `-L0` 啟動。

- **中文字幕可直接顯示**：開場前段看到六則，單行與雙行都正常，沒有亂碼或缺字。
- **字型不是粉圓**：播放器使用系統後備黑體。隨附的 libVLC 外掛沒有 libass，SRT 也無法指定字型；要用粉圓，須修改補丁 DLL 載入字型。
- 尚未測到酒吧段落、對話選項與後續遊戲流程。

```powershell
python tools/stage_game.py "<安裝目錄>\WC4_Enhanced"   # 首次建立副本
python tools/stage_game.py                             # 之後只同步字幕
tools\preview_game.cmd
```

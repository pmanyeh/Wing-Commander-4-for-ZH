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

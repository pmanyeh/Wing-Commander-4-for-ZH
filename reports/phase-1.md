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
- **字型為粉圓 2.1**：以下節的補丁載入，字形與大小同測試影片，行距略窄。未套用補丁時，播放器使用系統後備黑體。
- 從開場經酒吧（幫老兵、插手鬥毆）到戰機升空，字幕與影片銜接正常。

```powershell
python tools/stage_game.py "<安裝目錄>\WC4_Enhanced"   # 首次建立副本
python tools/stage_game.py                             # 之後只同步字幕
tools\preview_game.cmd
```

## 遊戲內字型

libVLC 透過 DirectWrite 依名稱查詢系統字型，看不到未安裝的檔案。[VlcFont.cpp](../src/text/VlcFont.cpp) 攔截這項查詢，在遊戲程序內加入 `zh-TW/fonts/` 的粉圓，不需安裝到 Windows（需 Windows 10 1703 以上）。字型檔不存在時改用系統字型，並在 `wc4w_en.log` 記錄一行，遊戲照常執行。

[build_patch.py](../tools/build_patch.py) 以上游 0.11.3 原始碼加上此模組重建 `dwrap.dll`，與遊戲附的版本相同，並放入遊戲副本。原 DLL 備份在 `build/patch/dwrap.original.dll`。編譯參數必須含 `/sdl`，缺少時遊戲啟動即當機。

需要 Visual Studio C++（v14.44 工具組）、[字型設定](../config/typography.json)指向的字型檔，以及 `references/` 下的固定版本：

| 位置 | 來源 |
|---|---|
| `wc4enh` | [上游補丁](https://github.com/mattwells77/Wing_Commander_IV_Enhancement_Patch) `wc4w_en_v0.11.3` |
| `libvlcpp` | [libvlcpp](https://github.com/videolan/libvlcpp) `3f9e8d1` |
| `vlc-3.0.21/sdk` | [VLC 3.0.21 Win32 7z](https://download.videolan.org/pub/videolan/vlc/3.0.21/win32/) 內的 `sdk` |

```powershell
python tools/build_patch.py
```

## 對話選項

全遊戲有 35 組、70 句選項，已譯酒吧的 2 組 4 句，見 [choices.tsv](../translations/zh-TW/choices.tsv)。

[ChoiceText.cpp](../src/text/ChoiceText.cpp) 以遊戲傳來的英文查表，用粉圓繪製在影片上。輸入、上下位置與分支仍由遊戲控制；沒有譯文或繪製失敗時顯示原文。字級與顏色在 [typography.json](../config/typography.json) 的 `choice` 與 `choiceColors`，數值同三代。

遊戲內實測：

- 兩組選項都以中文出現。「幫他一把吧。」在下方，即上下順序不固定，由遊戲決定。
- 第一組以方向鍵上下切換，反白正確跟隨。兩組選定後選項消失，並接到對應的影片。
- 之後進入與「狂人」的模擬空戰，沒有當機。

未實測：滑鼠操作、「好好訓他一頓。」與「不關我的事。」兩條分支，以及重看對話時已鎖定的選項（只通過 [check_choice.cpp](../tools/check_choice.cpp) 的狀態檢查）。

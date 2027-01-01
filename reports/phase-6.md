# 《銀河飛將 IV》P6｜Apple 晶片 Mac 版

移植自三代的 Mac 版（`integration/macos-wine-pr1`，1.0.1 候選版）。一個 ZIP 同時支援 Wine 與 CrossOver，由原生的 `WC4-ZH.app` 安裝、設定與啟動。**還沒有在真正的 Mac 上執行過遊戲。** 玩家說明見 [mac-readme.txt](mac-readme.txt)。

## 建置

```powershell
python tools/build_launcher.py --package      # 先完成 Windows 版
python tools/package_mac.py --pin             # 把版本與 files.tsv 的雜湊寫進 Mac 啟動器
git push origin main:build/mac-<版本>          # 提交後推送到 build/mac-* 分支
gh workflow run mac.yml --ref build/mac-<版本> # 如果 Actions 沒有自動啟動
gh run download <編號> -n MacHelper-arm64 -D build/mac
python tools/package_mac.py --helper build/mac/MacHelper.zip
```

啟動器只接受同一次 Windows 建置的清單。重建 Windows 版後要重新 `--pin` 並重新編譯，否則打包會停止。

[Actions](../.github/workflows/mac.yml) 只取出 `src/mac`，不含遊戲檔案。三代的 arm64 執行器排不到機器，因此改用 `macos-15-intel` 執行測試，再交叉編譯 arm64。私人 repo 的 macOS 執行時間以十倍計算，平常的推送不會觸發。先推送 `main` 再推送建置分支時，兩者沒有差異，Actions 不會自動啟動，要手動觸發。

## 沿用三代的調整

- 用 DXMT 取代 Wine 內建的 D3D11。Wine、DXMT 與函式庫的版本和雜湊都和三代相同，安裝時才下載。
- 關閉增強版音樂，避免切出全螢幕時卡死。四代沒有重現過這個問題，先比照三代。
- 登記粉圓體，並把 Wine 找不到的 `Noto Sans CJK SC` 指向它，否則影片字幕是方框。
- 安裝失敗時還原舊副本，重新安裝保留存檔與設定，執行中上鎖。
- App 被 macOS 移到隨機路徑執行時，請玩家指定套件資料夾。
- 另存一份藍牙 Xbox 手把的配置（045e:0b13）。

## 四代不同的地方

| 項目 | 三代 | 四代 |
|---|---|---|
| NX 相容旗標 | `WC3W.EXE`、`XANLIB.DLL` | `wc4dvd.exe`、`Xanlib.dll`、`mpeg2.dll`、`dxmci.dll`。主程式會載入後兩個，缺一個都會讓 Wine 放棄 NX。見 [nx.tsv](../src/mac/wine/runtime/tools/nx.tsv) |
| NUMA 修補 | 改 `wc3en.dll` 兩處 | 不需要。`dwrap.dll` 動態連結 `CONCRT140.dll`，沒有那段程式 |
| 中文化檔案 | 從 GitHub 發行頁下載 | 直接附在 ZIP 裡，四代尚未公開發行 |
| 讀取存檔 | 用參數直接讀檔 | 主程式沒有這個參數，由「值勤名冊」讀取 |
| 影片路徑 | 啟動參數 | `wc4w_en.ini` 的 `[MOVIES] PATH`，避免和 `-chicken` 衝突 |
| 原始母帶 | 有四組分支要對調 | 檔名相同，不用對調 |
| 其他設定 | | 設定 `WC4.CFG` 的語言與字幕，補上 `[MOUSE_SPACE]` 滾輪設定，Alt+J 視窗的微軟正黑體改用粉圓體 |

## 驗證

- `Xanlib.dll` 補上旗標後的雜湊和三代實機用過的 `XANLIB.DLL` 相同。
- 在 Windows 用補上四個旗標的副本執行，確認 DEP 已開啟。片頭影片、對話選項、第一個任務的飛行畫面、通訊影片與中文字幕都正常，沒有當機。
- 逐一核對主程式、`dwrap.dll`、libVLC 等檔案的匯入函式，這版 Wine 引擎都有提供。這只代表載得起來，不代表行為相同。
- [Actions 建置](https://github.com/pmanyeh/Wing-Commander-4-for-ZH/actions/runs/53140015835)（beta16）以替代檔案執行 [Test.swift](../src/mac/Test.swift) 與 [test_wine.sh](../src/mac/test_wine.sh)：建立副本、失敗還原、設定、原始母帶、清單竄改、重新安裝與啟動參數。

尚未驗證：實際安裝與啟動、影片流暢度、字幕字型、聲音、手把、全螢幕切換、存讀檔，以及 CrossOver 的全部流程。Wine 引擎的下載與解壓步驟沿用三代，四代的流程沒有重跑。CrossOver 版沒有套用 NX 旗標與字型登記，做法和三代相同。

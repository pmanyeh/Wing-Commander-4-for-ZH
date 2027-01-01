《銀河飛將 IV》正體中文版  0.9.0-beta16（Mac 測試版）
Apple 晶片 Mac  /  需自備 Windows 30 週年版（GOG 或 Steam）

這是玩家製作的正體中文化套件，不含遊戲本體。
Mac 版的安裝程式與啟動器通過了自動化測試，但還沒有在真正的 Mac 上玩過。
請先備份重要資料，並把遇到的問題告訴我們。

選擇執行方式
  Wine（免費）    需要 macOS 15 以上和 Rosetta 2。安裝時另外下載 Wine 等元件。
                  遊戲資料夾請預留 14 GB，GOG 離線安裝檔請預留 32 GB。
  CrossOver       需要 macOS 13 以上，並自備 CrossOver。請預留 8 GB。
  兩種方式的副本、設定與存檔各自獨立，也不會改動原版。

安裝
  1. 完整解壓縮，把整個資料夾移到要長期存放的位置，例如個人資料夾裡的 Games。
     WC4-ZH.app、Files.tsv、Patch、runtime 和 .command 檔要放在一起。
     Wine 版的遊戲會裝在這個資料夾裡，請避開會同步到 iCloud 的「桌面」和「文件」。
  2. 開啟 WC4-ZH.app。如果它要你選擇資料夾，請選剛才解壓縮的資料夾。
     程式沒有經過 Apple 公證，系統可能會阻擋。請先確認檔案來源，
     再到「系統設定 > 隱私權與安全性」決定是否允許。不要關閉整個系統的安全功能。
  3. 選擇「Wine（免費）」或「CrossOver」。

  Wine        選「選擇遊戲資料夾」，指定從 Windows 電腦複製過來、裡面有 WC4_Enhanced
              的遊戲資料夾。也可以選 GOG 的 setup_….exe，所有 .bin 要放在同一層。
  CrossOver   先在容器的 C 槽安裝原版，確認原版可以執行，再關閉遊戲。
              在 CrossOver 按 Open C: Drive 找到 WC4_Enhanced 資料夾，拖進選取視窗。
              中文副本會建立在 C:\WC4-ZH-0.9.0-beta16。

  驗證檔案要讀取約 7 GB，可能需要幾分鐘。

開始遊戲
  選「開始遊戲」。有存檔時會先開啟「值勤名冊」，可以讀取進度或開始新遊戲。
  讀取進度後，按右下角的返回鍵繼續。
  遊戲內的語言請保持 English，字幕保持開啟。

  在 Mac 上，說明文件裡的 Alt 通常是 Command 鍵。
      離開遊戲            Command + X
      飛行選項            Command + O
      控制器設定          Command + J
      切換全螢幕與視窗    Command + Return
  其他按鍵請看「操作速查卡.pdf」。

飛行與遊戲設定
  可以調整操控裝置、通話底色、滑鼠與搖桿死區、轉向行程、相對移動靈敏度、
  滑鼠滾輪油門、反轉 Y 軸、全螢幕、輸入法、畫面平滑和影片版本。
  第一次改用原始母帶版影片時，要從原版匯入，請預留 11 GB。
  增強版音樂在 Wine 版停用：三代測到，開啟時從全螢幕切出去可能會卡死。

密技（原版遊戲內建的功能，在選單勾選，僅限本次啟動）
      Ctrl + W            摧毀目前鎖定的目標，友軍也會被摧毀
      Ctrl + Command + W  摧毀附近所有可攻擊的目標

存檔
  選「開啟副本」可以看到存檔，也就是 00000000.WSG 至 00000099.WSG 和索引 WSG_NDX.WSG。
  備份或搬移時，請先關閉遊戲，把全部 .WSG 檔一起複製。
  CrossOver 版不會自動匯入原版存檔。Wine 版會一併複製來源資料夾裡的存檔；
  GOG 版的存檔在 Windows 的 %APPDATA%\wc4w_en，要自己複製過去。

換新版與重新安裝
  新版請解壓縮到新資料夾並重新安裝，再把舊副本的全部 .WSG 檔複製到新副本。
  確認讀得到進度後，再移除舊版。
  Wine 版的「重新安裝」會保留同一個資料夾裡的存檔和設定。

移除
  備份存檔後，Wine 版刪除整個安裝包資料夾，CrossOver 版刪除 C 槽裡的中文副本資料夾。

遇到問題
  影片字幕變成方框    Wine 版請選「重新安裝」，會重新登記字型。
  影片一頓一頓        Wine 版請選「重新安裝」，會重新套用相容旗標。
  影片直接跳過        副本少了那段影片。請先確認原版影片完整，再選「重新安裝」。
  安裝中斷            看到「仍在執行」但確定沒有時，按 Command + Shift + 句點顯示隱藏檔。
                      先備份 prefix 資料夾。prefix/drive_c 裡如果有 wc4-install 開頭的資料夾，
                      先確認裡面 old-zh、old-en 的存檔，再刪除空資料夾 .install-lock。
  CrossOver 沒有啟動  在同一個容器按 Run Command，執行：
      cmd.exe /d /c "cd /d C:\WC4-ZH-0.9.0-beta16 && wc4dvd.exe -L0"
  回報時請附上晶片型號、macOS 版本、執行方式、商店版本和操作步驟。
  Wine 版請附「安裝紀錄.log」或「遊戲紀錄.log」。分享前請遮住個人資訊，不要附上遊戲檔案。

和 Windows 版的差別
  沒有輕量安裝、影片鑑賞室、平台存檔同步、ZIP 存檔管理和按鍵搜尋。

致謝與授權
  Wine 執行方式由 IsleFan 為三代製作，四代沿用並調整。元件與授權見 runtime/licenses/README.txt。
  30 週年版的增強補丁由 mattwells77 製作，採 MIT 授權，全文在 Patch/License_Files/wc4enh-MIT.txt。
  粉圓體的授權全文在 Patch/zh-TW/fonts。遊戲名稱、角色及商標屬原權利人所有。

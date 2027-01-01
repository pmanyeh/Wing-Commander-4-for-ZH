Wine 版使用的第三方元件與授權
================================

本套件「不含」任何《Wing Commander IV》遊戲檔案。遊戲需由使用者自備正版
（GOG 或 Steam 的 Windows 版 30th Anniversary Edition）。遊戲名稱、角色及商標歸原權利人所有。
本套件為玩家自製，與 Electronic Arts、Origin Systems、GOG、Valve、Apple、CodeWeavers 無關。

Wine 方案與原始腳本由 IsleFan 為三代製作：https://github.com/pmanyeh/Wing-Commander-3-for-ZH/pull/1

【安裝時才從上游下載，不隨套件附帶；下載後以 SHA-256 核對】

1. Wine 10.0（Sikarugir 建置，rev 8），安裝到 runtime/wine/sk10/wswine.bundle
   授權：GNU LGPL 2.1 以上  https://www.winehq.org/license
   來源：https://github.com/Sikarugir-App/Engines （v1.0）
   原始碼：https://github.com/Sikarugir-App/wine 、https://gitlab.winehq.org/wine/wine
   安裝時的改動：d3d11、dxgi、d3d10core、winemetal 換成下列 DXMT 的檔案。

2. DXMT 0.81，安裝到上述引擎內
   授權：GNU LGPL 2.1 以上
   來源與原始碼：https://github.com/3Shain/dxmt （v0.81，未修改）

3. Wine 引擎所需的函式庫，安裝到 runtime/wine/sk10/libs
   FreeType、MoltenVK、GStreamer、GLib、GnuTLS、SDL2 等，取自 wine-staging-11.21-macos-x64.tar.xz。
   來源：https://github.com/Gcenx/macOS_Wine_builds/releases/tag/11.21
   各自依其原專案授權（FTL/GPLv2、Apache 2.0、LGPL、zlib 等）。

4. innoextract 1.9，只在選擇 GOG 離線安裝檔時解到暫存資料夾
   授權：zlib，全文見 innoextract-1.9-windows.zip 的 license/
   來源：https://github.com/dscharrer/innoextract/releases/tag/1.9 （官方 Windows 版，未修改）

【隨套件附帶】

5. 正體中文化：Patch 資料夾。內含 wc4enh（MIT，見 Patch/License_Files/wc4enh-MIT.txt）與
   粉圓體（SIL OFL 1.1，見 Patch/zh-TW/fonts）。

【對遊戲檔案的改動】
   只改安裝包裡的副本：wc4dvd.exe、Xanlib.dll、mpeg2.dll、dxmci.dll 各 1 個位元組（補上 NX 相容旗標）。
   位置與修改後的 SHA-256 列在 runtime/tools/nx.tsv。原始遊戲資料夾不會被更動。

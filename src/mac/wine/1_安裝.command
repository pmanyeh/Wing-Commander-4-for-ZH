#!/bin/bash
# 《銀河飛將 IV》正體中文版的 Wine 安裝程式（@VERSION@）
# 移植自三代，原始方案由 IsleFan 提供：https://github.com/pmanyeh/Wing-Commander-3-for-ZH/pull/1
# 用法：bash 1_安裝.command（以對話框操作）
#   進階：1_安裝.command --source <遊戲資料夾 或 GOG 安裝檔 .exe> [--yes]
source "$(dirname "$0")/runtime/tools/env.sh" || exit 1
cd "${ROOT:?}" || exit 1
source "$RT/tools/swap.sh" || exit 1
source "$RT/tools/dependencies.sh" || exit 1

SOURCE=""; YES=0
while [ $# -gt 0 ]; do
    case "$1" in
        --source) [ $# -ge 2 ] || exit 2; SOURCE="$2"; shift 2 ;;
        --yes) YES=1; shift ;;
        *) echo "未知參數：$1" >&2; exit 2 ;;
    esac
done

WORK="$(mktemp -d)" || exit 1
TX=""; SWAPPING=0; LOCKED=0
cleanup() {
    trap '' INT TERM HUP
    if [ "$SWAPPING" = 1 ] && ! rollback_pair; then
        echo "無法完整還原。請先備份 $TX 中的 old-zh 和 old-en，再檢查原目錄。" >&2
        TX=""
        LOCKED=0
    fi
    if [ -n "$TX" ]; then rm -rf "${TX:?}"; fi
    if [ "$LOCKED" = 1 ]; then rmdir "$ROOT/.install-lock"; fi
    rm -rf "${WORK:?}"
}
trap cleanup EXIT
trap 'exit 130' INT TERM HUP
say()  { echo "▶ $*"; }
fail() {
    echo "✖ $*"
    [ "$YES" = 1 ] || osascript -e 'on run a' -e 'display alert "安裝失敗" message (item 1 of a) as critical' -e 'end run' "$*" >/dev/null 2>&1
    exit 1
}
ask() {  # ask "訊息" "按鈕1" "按鈕2" ... → 印出按下的按鈕
    local msg="$1"; shift
    local btns; btns=$(printf '"%s",' "$@"); btns="${btns%,}"
    osascript -e "button returned of (display dialog \"$msg\" with title \"銀河飛將 IV 中文版安裝\" buttons {$btns} default button 1)" 2>/dev/null
}
sha_ok() { [ "$(shasum -a 256 "$1" 2>/dev/null | cut -d' ' -f1)" = "$2" ]; }

# get <說明> <檔名> <網址> <sha256>：找已下載的檔案，沒有就下載；路徑放在 GOT
DL="$RT/downloads"
get() {
    local d http
    for d in "$DL" "$ROOT" "$HOME/Downloads"; do
        if [ -f "$d/$2" ] && sha_ok "$d/$2" "$4"; then
            say "${1}：使用已下載的 $d/$2"; GOT="$d/$2"; return
        fi
    done
    say "${1}：下載 $2 …"
    mkdir -p "$DL" || fail "無法建立下載目錄"
    if ! http=$(curl -q -L --fail --retry 2 --progress-bar -w '%{http_code}' -o "$WORK/download" "$3"); then
        fail "下載失敗（${1}，HTTP ${http}）。請回報此網址與錯誤碼：$3"
    fi
    [ "$http" = 200 ] || fail "未取得完整檔案（${1}，HTTP ${http}）：$3"
    sha_ok "$WORK/download" "$4" || fail "$1 的檢查碼不符，已捨棄。請重新執行安裝。"
    mv "$WORK/download" "$DL/$2" || fail "無法儲存下載檔"
    GOT="$DL/$2"
}
# 同一個 APFS 磁碟內用 clone 複製，幾乎不佔空間；不能 clone 時改一般複製
copy() { cp -cRp "$1" "$2" 2>/dev/null || ditto "$1" "$2"; }
ini_set() { LC_ALL=C sed -i '' "s/^$2=[0-9]*/$2=$3/" "$1" && LC_ALL=C grep -q "^$2=$3" "$1" || fail "設定 $(basename "$1") 的 $2 失敗"; }

echo "==== 《銀河飛將 IV》正體中文版 Wine 安裝 ===="

# 1. 系統檢查（DXMT 0.81 的 winemetal.so 要求 macOS 15 以上）
OSV=$(sw_vers -productVersion)
[ "${OSV%%.*}" -ge 15 ] || fail "需要 macOS 15 Sequoia 以上（目前 ${OSV}）"
[ "$(sysctl -n hw.optional.arm64 2>/dev/null)" = 1 ] || fail "只支援 Apple 晶片（M1 以後）的 Mac"
/sbin/mount | grep -F "$(df "$ROOT" | awk 'END{print $1}') on " | grep -q '(apfs' || fail "請把安裝包放在 Mac 內建磁碟（或 APFS 格式的磁碟）再安裝"
say "macOS ${OSV}，Apple 晶片"
if ! arch -x86_64 /usr/bin/true 2>/dev/null; then
    if [ "$YES" = 1 ] || [ "$(ask "這台 Mac 尚未安裝 Rosetta 2（執行 Wine 必需）。要現在安裝嗎？" "安裝" "取消")" = "安裝" ]; then
        softwareupdate --install-rosetta --agree-to-license || fail "Rosetta 2 安裝失敗"
    else
        exit 1
    fi
fi
MANIFEST="$ROOT/Files.tsv"; PATCH="$ROOT/Patch"
sha_ok "$MANIFEST" @MANIFEST_SHA@ && [ -f "$PATCH/dwrap.dll" ] || fail "中文化內容不完整，請重新解壓縮整個套件"

# 2. 既有安裝
if [ -f "$ZHDIR/wc4dvd.exe" ] && [ "$YES" != 1 ] && [ "${WC4_GUI:-0}" != 1 ]; then
    [ "$(ask "已經安裝過了。要重新安裝嗎？（存檔與設定會保留，請先關閉遊戲）" "重新安裝" "取消")" = "重新安裝" ] || exit 0
fi

# 3. 選擇遊戲來源
if [ -z "$SOURCE" ]; then
    KIND=$(ask "請選擇你的《Wing Commander IV 30th Anniversary Edition》來源：

• 遊戲資料夾：已安裝好、裡面有 WC4_Enhanced 的資料夾
• GOG 安裝檔：setup_….exe（.bin 檔要放在同一個資料夾）" "遊戲資料夾" "GOG 安裝檔" "取消")
    case "$KIND" in
        "遊戲資料夾") SOURCE=$(osascript -e 'POSIX path of (choose folder with prompt "選擇遊戲資料夾（裡面有 WC4_Enhanced）")' 2>/dev/null) ;;
        "GOG 安裝檔") SOURCE=$(osascript -e 'POSIX path of (choose file with prompt "選擇 GOG 安裝檔 setup_….exe")' 2>/dev/null) ;;
        *) exit 0 ;;
    esac
    [ -n "$SOURCE" ] || exit 0
fi
if [ -d "$SOURCE" ]; then
    SOURCE="$(cd "$SOURCE" && pwd -P)"
    [ -f "$SOURCE/WC4_Enhanced/wc4dvd.exe" ] && SOURCE="$SOURCE/WC4_Enhanced"
    [ -f "$SOURCE/wc4dvd.exe" ] || fail "這個資料夾裡找不到 WC4_Enhanced/wc4dvd.exe：$SOURCE"
    case "$SOURCE/" in "$ROOT/"*) fail "請選擇原本的遊戲資料夾，不要選安裝包裡面的副本" ;; esac
    case "$ROOT/" in "$SOURCE/"*) fail "請將安裝包移到遊戲資料夾以外" ;; esac
    MODE=folder; NEED=14
elif [ -f "$SOURCE" ] && [[ "$SOURCE" == *.[eE][xX][eE] ]]; then
    SOURCE="$(cd "$(dirname "$SOURCE")" && pwd -P)/$(basename "$SOURCE")"
    MODE=installer; NEED=32
else
    fail "無法辨識的來源：$SOURCE"
fi
say "遊戲來源：$SOURCE"
FREE=$(df -g "$ROOT" | awk 'END{print $4}')
[ "$FREE" -ge "$NEED" ] || fail "磁碟空間不足：需要約 $NEED GB，目前剩 $FREE GB"

mkdir "$ROOT/.install-lock" 2>/dev/null || fail "遊戲或安裝程式仍在執行，或上次操作中斷，請看 README.txt 的「安裝中斷」"
LOCKED=1

# 4. Wine 引擎與 DXMT（先在暫存資料夾組好再放到定位）
prepare_dependencies
if [ -f "$ENGINE_DIR/wswine.bundle/.wc4-ready" ]; then
    say "Wine 引擎已安裝"
else
    get "Wine 引擎（約 166 MB）" WS12WineSikarugir10.0_8.tar.xz \
        https://github.com/Sikarugir-App/Engines/releases/download/v1.0/WS12WineSikarugir10.0_8.tar.xz \
        2a6bcf2a3bf13cddf825599b6bc1e3659cbf71e1282c6d77141a92f6ac8d4c68
    WINE_TAR="$GOT"
    get "DXMT 顯示元件（約 35 MB）" dxmt-v0.81.tar.gz \
        https://github.com/3Shain/dxmt/releases/download/v0.81/dxmt-v0.81.tar.gz \
        476e59eccd974c3dc74510ea8a9d8d923684414ff1a67c3c76d919cc05eccbe3
    say "解開 Wine 引擎…"
    NEW="${ENGINE_DIR:?}/new"
    rm -rf "${NEW:?}"
    mkdir -p "$NEW" "$WORK/dxmt"
    tar -xJf "$WINE_TAR" -C "$NEW" && tar -xzf "$GOT" -C "$WORK/dxmt" || fail "解開 Wine 引擎失敗"
    # Wine 內建的 D3D11 在三代會全黑，換成 DXMT（D3D11 → Metal）
    W="$NEW/wswine.bundle/lib/wine"; D="$WORK/dxmt/v0.81"
    for a in i386-windows x86_64-windows; do
        for d in d3d11 dxgi d3d10core winemetal; do cp "$D/$a/$d.dll" "$W/$a/$d.dll" || fail "安裝 DXMT 失敗"; done
    done
    cp "$D/x86_64-unix/winemetal.so" "$W/x86_64-unix/" || fail "安裝 DXMT 失敗"
    touch "$NEW/wswine.bundle/.wc4-ready"
    rm -rf "${ENGINE_DIR:?}/wswine.bundle"
    mv "$NEW/wswine.bundle" "$ENGINE_DIR/" || fail "安裝 Wine 引擎失敗"
    rm -rf "${NEW:?}"
fi

# 5. 建立 Wine 環境
test -x "$ENGINE_DIR/wswine.bundle/bin/wine" && test -x "$ENGINE_DIR/wswine.bundle/bin/wineserver" || fail "Wine 引擎不完整"
if [ ! -f "$WINEPREFIX/system.reg" ]; then
    say "建立 Wine 環境（第一次約需 1 分鐘）…"
    wine wineboot -i >/dev/null 2>&1
    wineserver -w
    [ -f "$WINEPREFIX/system.reg" ] || fail "Wine 環境建立失敗"
fi
C="${WINEPREFIX:?}/drive_c"
[ -d "$C" ] && [ ! -L "$C" ] || fail "無法確認 Wine C 槽"
mkdir -p "$(dirname "$ENDIR")" || fail "無法建立遊戲目錄"
TX=$(mktemp -d "$C/wc4-install.XXXXXX") || fail "無法建立暫存目錄"

# 6. 每次安裝使用獨立目錄，保留中斷時的復原資料
if [ "$MODE" = installer ]; then
    say "解開 GOG 安裝檔（約 26 GB，需要幾分鐘）…"
    mkdir "$TX/gog" || fail "無法建立解壓目錄"
    ( cd "$(dirname "$SOURCE")" && wine "$WORK/inno/innoextract.exe" -e -q -d "C:\\${TX##*/}\\gog" "$(basename "$SOURCE")" ) >"$WORK/inno.log" 2>&1 || {
        tail -5 "$WORK/inno.log"; fail "解開安裝檔失敗，請確認所有 .bin 檔和 .exe 放在同一個資料夾。"
    }
    wineserver -w
    EXE=$(find "$TX/gog" -iname wc4dvd.exe -path '*WC4_Enhanced*' -print -quit)
    [ -n "$EXE" ] || { tail -5 "$WORK/inno.log"; fail "解開安裝檔失敗。請確認所有 .bin 檔和 .exe 放在同一個資料夾。"; }
    SOURCE="$(dirname "$EXE")"
fi
say "複製遊戲檔案…"
link=$(find "$SOURCE" -type l -print -quit) || fail "無法讀取來源目錄"
[ -z "$link" ] || fail "來源含符號連結，請使用完整的原版資料夾"
mkdir "$TX/en" || fail "無法準備英文版"
for f in "$SOURCE"/*; do
    n=$(basename "$f")
    [ "$n" = Master_FMVs_Source ] && continue      # 原始母帶影片（10.7 GB）可以之後再從啟動器匯入
    copy "$f" "$TX/en/$n" || fail "複製 $n 失敗"
done
chmod -R u+w "$TX/en"
if [ "$MODE" = installer ]; then rm -rf "${TX:?}/gog"; fi
# verify <類別> <資料夾>：依 Files.tsv 平行核對 SHA-256
verify() {
    rm -f "${WORK:?}"/sum.*
    awk -F'\t' -v k="$1" -v o="$WORK/sum." '$1==k && $3!="-" {print $3 "  " $2 > (o NR%8); n++} END {if (!n) exit 1}' "$MANIFEST" || return 1
    ( cd "$2" && printf '%s\0' "$WORK"/sum.* | xargs -0 -n1 -P8 shasum -a 256 -c 2>/dev/null ) >"$WORK/result"
    [ "$(grep -c ': OK$' "$WORK/result")" = "$(cat "$WORK"/sum.* | wc -l | tr -d ' ')" ] && return 0
    grep -v ': OK$' "$WORK/result" | head -5
    return 1
}
say "核對遊戲檔案（約 7 GB）…"
verify game "$TX/en" || fail "遊戲檔案不完整、已被修改，或不是 30 週年紀念版（GOG／Steam）。請用未修改的原版重新安裝。"

# 7. 替四個舊檔補上 NX 相容旗標（各改 1 個位元組，位置與結果在 nx.tsv）。
#    少了它，Wine 會把所有記憶體設成可執行，三代的影片在 Apple 晶片上因此只剩約 5 fps。
#    四代比三代多載入 mpeg2.dll 與 dxmci.dll，任何一個沒補都會讓整個程式退回原狀。
while IFS=$'\t' read -r name offset sum; do
    printf '\001' | dd of="$TX/en/$name" bs=1 seek="$offset" conv=notrunc 2>/dev/null
    sha_ok "$TX/en/$name" "$sum" || fail "修正 $name 失敗"
done <"$RT/tools/nx.tsv"

# 8. 中文版：複製一份英文版再套用中文化
say "套用中文化…"
copy "$TX/en" "$TX/zh" || fail "建立中文版失敗"
ditto "$PATCH" "$TX/zh" || fail "套用中文化失敗"
verify patch "$TX/zh" || fail "中文化檔案核對失敗"
preserve_profile "$ZHDIR" "$TX/zh" || fail "無法保留中文版進度"
if [ -d "$ZHDIR/Master_FMVs_Source" ]; then
    copy "$ZHDIR/Master_FMVs_Source" "$TX/zh/Master_FMVs_Source" || fail "無法保留已匯入的原始母帶影片"
else
    LC_ALL=C sed -i '' 's/^PATH=[^[:cntrl:]]*/PATH=Master_FMVs_Upscaled\\/' "$TX/zh/wc4w_en.ini" || fail "設定影片路徑失敗"
fi
ini_set "$TX/zh/wc4w_en.ini" UAC_AWARE 0          # 存檔放在中文版資料夾，和英文版分開
# WC4.CFG：0x72 是語言（0 英文，中文由此取代），0x76 是影片字幕
printf '\000\000\000\000\001\000\000\000' | dd of="$TX/zh/WC4.CFG" bs=1 seek=114 conv=notrunc 2>/dev/null || fail "設定 WC4.CFG 失敗"
# 原版把滾輪寫在 [MOUSE]，增強補丁讀的卻是 [MOUSE_SPACE]
LC_ALL=C grep -q '^\[MOUSE_SPACE\]' "$TX/zh/wc4w_en_ingame.ini" ||
    printf '\r\n[MOUSE_SPACE]\r\nMOUSE_WHEEL_UP=18\r\nMOUSE_WHEEL_DOWN=19\r\n' >>"$TX/zh/wc4w_en_ingame.ini"

# 9. 字型：Wine 的中文後備字型固定找 Noto Sans CJK SC，沒有就顯示方框，改指向粉圓體。
#    Alt+J 視窗用的微軟正黑體在 Mac 上也沒有。
say "登記字型…"
FONT=jf-openhuninn-2.1
cp "$PATCH/zh-TW/fonts/$FONT.ttf" "$C/windows/Fonts/" || fail "安裝字型失敗"
wine reg add 'HKLM\Software\Microsoft\Windows NT\CurrentVersion\Fonts' /v "$FONT (TrueType)" /t REG_SZ /d "$FONT.ttf" /f >/dev/null 2>&1 || fail "登記字型失敗"
for name in 'Noto Sans CJK SC' 'Microsoft JhengHei UI' 'Microsoft JhengHei'; do
    wine reg add 'HKCU\Software\Wine\Fonts\Replacements' /v "$name" /t REG_SZ /d "$FONT" /f >/dev/null 2>&1 || fail "登記字型失敗"
done
wineserver -w

preserve_profile "$ENDIR" "$TX/en" || fail "無法保留英文版進度"
# 三代測到：開啟增強版音樂時，進過場影片的瞬間切出全螢幕會卡死。重新安裝會帶回舊設定，所以放在最後。
for lang in zh en; do ini_set "$TX/$lang/wc4w_en.ini" ENABLE_MUSIC_ENHANCEMENTS 0; done

# 10. 兩份副本皆就位才清除舊版，失敗由 EXIT 還原
swap_pair || fail "放置遊戲檔案失敗，將嘗試還原舊版"

say "安裝完成。請開啟 WC4-ZH.app，選擇 Wine。"
[ "${WC4_GUI:-0}" != 1 ] || exit 0
[ "$YES" = 1 ] || osascript -e 'display dialog "安裝完成！

請開啟 WC4-ZH.app，選擇 Wine。" with title "銀河飛將 IV 中文版安裝" buttons {"好"} default button 1' >/dev/null 2>&1
exit 0

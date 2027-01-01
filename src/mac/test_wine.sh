#!/bin/bash
# Run the real installer on a Mac with stand-in game files and a stand-in Wine.
# Nothing is downloaded, and no game data is needed.
set -eu
here="$(cd "$(dirname "$0")" && pwd -P)"
lab="$(cd "$(mktemp -d)" && pwd -P)"
trap 'rm -rf "${lab:?}"' EXIT
die() { echo "FAIL: $*"; [ ! -f "$lab/log" ] || tail -20 "$lab/log"; exit 1; }
sum() { shasum -a 256 "$1" | cut -d' ' -f1; }

kit="$lab/安裝 測試"; game="$lab/Store Copy/WC4_Enhanced"
cp -R "$here/wine" "$kit"
mkdir -p "$game/Master_FMVs_Upscaled/subtitles" "$game/Master_FMVs_Source" "$game/controllers/presets" \
         "$kit/Patch/Master_FMVs_Upscaled/subtitles" "$kit/Patch/zh-TW/fonts" "$lab/mock" "$lab/home"

# ---- Game and patch.
for name in wc4dvd.exe Xanlib.dll mpeg2.dll dxmci.dll; do head -c 600 /dev/zero >"$game/$name"; echo "$name" >>"$game/$name"; done
echo original >"$game/dwrap.dll"; echo data >"$game/Objects.tre"; echo film >"$game/Master_FMVs_Upscaled/SC_1.mp4"
echo english >"$game/Master_FMVs_Upscaled/subtitles/sc_1.en.srt"; echo source >"$game/Master_FMVs_Source/SC_1.mp4"
head -c 137 /dev/zero | tr '\0' '\7' >"$game/WC4.CFG"
head -c 128 /dev/zero >"$game/SFOSAVED.DAT"
printf '[MAIN]\r\nUAC_AWARE=2\r\nENABLE_MUSIC_ENHANCEMENTS=1\r\n[MOVIES]\r\nPATH=Master_FMVs_Source\\\r\nEXT=mp4\r\n' >"$game/wc4w_en.ini"
printf '[MAIN]\r\nWINDOWED=0\r\n[MOUSE]\r\nDEAD_ZONE=2\r\n' >"$game/wc4w_en_ingame.ini"
echo index >"$game/WSG_NDX.WSG"
echo chinese >"$kit/Patch/dwrap.dll"; echo 中文 >"$kit/Patch/Master_FMVs_Upscaled/subtitles/sc_1.en.srt"
echo font >"$kit/Patch/zh-TW/fonts/jf-openhuninn-2.1.ttf"
( cd "$game"; find . -type f | sed 's#^\./##' | while read -r f; do
    case "$f" in *.ini|WC4.CFG|SFOSAVED.DAT) s=- ;; WSG_NDX.WSG|Master_FMVs_Source/*) continue ;; *) s=$(sum "$f") ;; esac
    printf 'game\t%s\t%s\t1\n' "$f" "$s"; done
  cd "$kit/Patch"; find . -type f | sed 's#^\./##' | while read -r f; do printf 'patch\t%s\t%s\t1\n' "$f" "$(sum "$f")"; done ) >"$kit/Files.tsv"
cut -f1,2 "$here/wine/runtime/tools/nx.tsv" | while IFS=$'\t' read -r name offset; do
    cp "$game/$name" "$lab/fixed"; printf '\001' | dd of="$lab/fixed" bs=1 seek="$offset" conv=notrunc 2>/dev/null
    printf '%s\t%s\t%s\n' "$name" "$offset" "$(sum "$lab/fixed")"; done >"$lab/nx"
cp "$lab/nx" "$kit/runtime/tools/nx.tsv"
[ "$(wc -l <"$lab/nx" | tr -d ' ')" = 4 ] || die "expected four files in nx.tsv"
manifest=$(sum "$kit/Files.tsv")
find "$kit" -name '*.command' -o -name '*.sh' | while read -r f; do
    sed -i '' "s/@VERSION@/test/g; s/@MANIFEST_SHA@/$manifest/g" "$f"; bash -n "$f"; done

# ---- Wine and the system checks.
bin="$kit/runtime/wine/sk10/wswine.bundle/bin"
mkdir -p "$bin" "$kit/runtime/wine/sk10/libs"
touch "$bin/../.wc4-ready" "$kit/runtime/wine/sk10/libs/.wine-11.21"
cat >"$bin/wine" <<'W'
#!/bin/bash
printf '%s|' "$@" >>"$WINEPREFIX.calls"; echo "$PWD" >>"$WINEPREFIX.calls"
[ "$1" != wineboot ] || { mkdir -p "$WINEPREFIX/drive_c/windows/Fonts"; touch "$WINEPREFIX/system.reg"; }
W
printf '#!/bin/bash\n' >"$bin/wineserver"
printf '#!/bin/bash\necho 1\n' >"$lab/mock/sysctl"
printf '#!/bin/bash\n[ "$1" = -g ] && { echo "a b c 99"; exit; }\nexec /bin/df "$@"\n' >"$lab/mock/df"
printf '#!/bin/bash\necho "unexpected download" >&2; exit 1\n' >"$lab/mock/curl"
chmod +x "$bin"/* "$lab/mock"/*
install() { ( cd /; HOME="$lab/home" PATH="$lab/mock:$PATH" bash "$kit/1_安裝.command" --yes --source "$1" ) >"$lab/log" 2>&1; }

zh="$kit/prefix/drive_c/WC4-ZH-test"; en="$kit/prefix/drive_c/GOG Games/Wing Commander IV/WC4_Enhanced"
before=$(cd "$game" && find . -type f -exec shasum -a 256 {} + | sort | shasum -a 256)
install "$lab/Store Copy" || die "first install"
[ "$(cat "$zh/dwrap.dll")$(cat "$en/dwrap.dll")" = chineseoriginal ] || die "patch must only reach the Chinese copy"
while IFS=$'\t' read -r name offset s; do
    for copy in "$zh" "$en"; do [ "$(sum "$copy/$name")" = "$s" ] || die "flag missing: $copy/$name"; done; done <"$lab/nx"
[ "$(cat "$zh/Master_FMVs_Upscaled/subtitles/sc_1.en.srt")" = 中文 ] || die subtitles
[ ! -e "$zh/Master_FMVs_Source" ] || die "source movies should not be copied"
printf '[MAIN]\r\nUAC_AWARE=0\r\nENABLE_MUSIC_ENHANCEMENTS=0\r\n[MOVIES]\r\nPATH=Master_FMVs_Upscaled\\\r\nEXT=mp4\r\n' | cmp - "$zh/wc4w_en.ini" || die "Chinese ini"
grep -q '^UAC_AWARE=2' "$en/wc4w_en.ini" && grep -q '^ENABLE_MUSIC_ENHANCEMENTS=0' "$en/wc4w_en.ini" || die "English ini"
[ "$(grep -c MOUSE_WHEEL_UP=18 "$zh/wc4w_en_ingame.ini")" = 1 ] || die wheel
[ "$(xxd -p -s 113 -l 10 "$zh/WC4.CFG")" = 07000000000100000007 ] || die WC4.CFG
[ "$(grep -c 'Replacements' "$kit/prefix.calls")" = 3 ] && [ -f "$kit/prefix/drive_c/windows/Fonts/jf-openhuninn-2.1.ttf" ] || die fonts
after=$(cd "$game" && find . -type f -exec shasum -a 256 {} + | sort | shasum -a 256)
[ "$before" = "$after" ] || die "the original changed"

# ---- A second install keeps progress and settings.
echo save >"$zh/00000003.WSG"; echo mine >"$zh/WSG_NDX.WSG"; echo pad >"$zh/controllers/mine.joy"
sed -i '' 's/^ENABLE_MUSIC_ENHANCEMENTS=0/ENABLE_MUSIC_ENHANCEMENTS=1/; s/^PATH=.*/PATH=Master_FMVs_Source\\/' "$zh/wc4w_en.ini"
mkdir "$zh/Master_FMVs_Source"; echo kept >"$zh/Master_FMVs_Source/SC_1.mp4"
install "$game" || die reinstall
[ "$(cat "$zh/00000003.WSG" "$zh/WSG_NDX.WSG" "$zh/controllers/mine.joy" "$zh/Master_FMVs_Source/SC_1.mp4" | tr '\n' ' ')" = "save mine pad kept " ] || die "progress lost"
grep -q '^PATH=Master_FMVs_Source' "$zh/wc4w_en.ini" && grep -q '^ENABLE_MUSIC_ENHANCEMENTS=0' "$zh/wc4w_en.ini" || die "kept settings"
[ "$(grep -c MOUSE_WHEEL_UP=18 "$zh/wc4w_en_ingame.ini")" = 1 ] || die "wheel added twice"

# ---- Failures leave the installed copy alone.
echo changed >>"$game/Objects.tre"
if install "$game"; then die "accepted a modified game"; fi
grep -q '已被修改' "$lab/log" || die "wrong message"
[ "$(cat "$zh/00000003.WSG")" = save ] && [ ! -e "$kit/.install-lock" ] || die "failed install left a mess"
[ -z "$(find "$kit/prefix/drive_c" -maxdepth 1 -name 'wc4-install.*')" ] || die "temporary folder left"
if install "$zh"; then die "accepted its own copy"; fi
echo x >>"$kit/Files.tsv"
if install "$game"; then die "accepted a modified list"; fi

# ---- Swap and roll back with an error at each rename.
source "$here/wine/runtime/tools/swap.sh"
mv() { calls=$((calls + 1)); [ "$calls" != "$fault" ] || return 1; command mv "$@"; }
for fault in 0 1 2 3 4; do
    TX="$lab/swap$fault/stage"; ENDIR="$lab/swap$fault/English Game"; ZHDIR="$lab/swap$fault/中文版"; calls=0
    for dir in "$TX/en" "$TX/zh" "$ENDIR" "$ZHDIR"; do mkdir -p "$dir"; echo new >"$dir/wc4dvd.exe"; done
    echo old >"$ENDIR/wc4dvd.exe"; echo old >"$ZHDIR/wc4dvd.exe"; expected=new
    if ! swap_pair; then [ "$fault" != 0 ] && rollback_pair || die "rollback $fault"; expected=old; fi
    [ "$(cat "$ENDIR/wc4dvd.exe" "$ZHDIR/wc4dvd.exe" | tr '\n' ' ')" = "$expected $expected " ] || die "swap $fault"
done

# ---- The launch scripts.
( HOME="$lab/home" bash "$kit/2_啟動 中文版.command" && HOME="$lab/home" bash "$kit/3_啟動 英文版.command" ) >"$lab/log" 2>&1 || die launch
[ "$(tail -2 "$kit/prefix.calls")" = "$(printf 'wc4dvd.exe|-L0|%s\nwc4dvd.exe|-L0|%s' "$zh" "$en")" ] || die "launch arguments"
echo "PASS: Wine install, reinstall, failures, rollback and launch scripts"

"""Build dwrap.dll (wc4enh 0.11.3 plus our Chinese text) and stage it in the game copy.

python tools/build_patch.py
Needs Visual Studio C++ and, in references/ (see reports/phase-1.md):
wc4enh, libvlcpp and vlc-3.0.21/sdk. Upstream sources are only read.
"""
import hashlib
import json
from pathlib import Path
import shutil
import subprocess
import time

import choices
import controller_ui
import flight
import stage_game

ROOT = stage_game.ROOT
REF = ROOT / "references"
OUT = ROOT / "build/patch"
PINS = {"wc4enh": "6e92e18dada90a1cd9488a0f31e1fd8de9921cec",
        "libvlcpp": "3f9e8d1546771984be7393f660abe4e96e9a93d4"}
FONT_DIR = "zh-TW/fonts"
LIBS = "User32 Gdi32 Ole32 Shell32 Advapi32 WindowsApp Winmm Comdlg32 Uuid".split()


def git(repo, *args):
    return subprocess.run(["git", "-C", REF / repo, *args], check=True, capture_output=True, text=True).stdout


def replace(path, old, new):
    data = path.read_bytes()
    old, new = (s.replace("\n", "\r\n").encode("ascii") for s in (old, new))
    if data.count(old) != 1:
        raise SystemExit(f"{path.name}: 上游原始碼與預期不符：{old!r}")
    for wait in range(20):  # virus scanners hold on to files that were just written
        try:
            return path.write_bytes(data.replace(old, new))
        except PermissionError:
            time.sleep(0.25)
    raise SystemExit(f"無法寫入 {path}")


def patch_choices(src):
    """Hand translated choices to ChoiceText.cpp; the rest keep upstream's drawing."""
    movies, display = src / "Mod_Movies.cpp", src / "Display_DX11_Functions.cpp"
    replace(movies, '#include "libvlc_Movies.h"\n', '#include "libvlc_Movies.h"\n#include "ChoiceText.h"\n')
    tail = "DWORD unk1, char* text_buff, BYTE* p_pal_offsets) {\n\n"
    base = "static void Movie_Draw_Choice_Text(DRAW_BUFFER_MAIN* p_toBuff, LONG x, LONG y, "
    replace(movies, base + tail, base + tail.replace(")", ", bool highlight = false)"))
    head = "static void Movie_Draw_Choice_Text_Highlight(DRAW_BUFFER_MAIN* p_toBuff, DWORD x, DWORD y, "
    call = "    Movie_Draw_Choice_Text(p_toBuff, x, y, unk1, text_buff, p_pal_offsets"
    replace(movies, head + tail + call + ");", head + tail + call + ", true);")
    replace(movies, "    LONG text_y = 0;\n    LONG text_height = 18;\n", """    if (DrawMovieChoice(text_buff, is_top, highlight, p_pal_offsets, movie_height))
        return;

    LONG text_y = 0;
    LONG text_height = 18;
""")
    # Our layer goes wherever the game erases its own choice text.
    data = movies.read_bytes()
    if data.count(b"surface_gui->Clear_Texture(") != 5:
        raise SystemExit("Mod_Movies.cpp：清除選項的位置與預期不符")
    movies.write_bytes(data.replace(b"surface_gui->Clear_Texture(", b"ClearMovieChoices(), surface_gui->Clear_Texture("))
    replace(display, '#include "Display_DX11.h"\n', '#include "Display_DX11.h"\n#include "ChoiceText.h"\n')
    present = "    HRESULT hr = g_d3dSwapChain->Present(1, 0);\n"
    replace(display, present, "    if (present_type == PRESENT_TYPE::movie)\n        PresentMovieChoices();\n\n" + present)
    replace(display, "static void Surfaces_Destroy() {\n", "static void Surfaces_Destroy() {\n    ResetMovieChoices();\n")


def patch_missing(src):
    """Skip movie segments that have no file, as movies.ini does with -1.

    Upstream gives up on the whole sequence and returns to the original player. This
    release has no original movies, so the game would end with an error message. The
    game's own script asks for one movie that was never shipped: sc_3380.
    """
    vlc = src / "libvlc_Movies.cpp"
    replace(vlc, """    if (!p_retPath)
        return FALSE;

    p_retPath->assign(movie_dir);
""", """    std::string probe;
    if (!p_retPath) // only asks whether this branch can be played
        p_retPath = &probe;

    p_retPath->assign(movie_dir);
""")
    # A missing folder is still an error: that is a wrong setting, not a lost file.
    replace(vlc, """    //Debug_Info("Create_Movie_Path: %s", p_retPath->c_str());
    if (GetFileAttributesA(p_retPath->c_str()) == INVALID_FILE_ATTRIBUTES)
        return FALSE;
""", """    //Debug_Info("Create_Movie_Path: %s", p_retPath->c_str());
    if (GetFileAttributesA(p_retPath->c_str()) == INVALID_FILE_ATTRIBUTES) {
        if (GetLastError() != ERROR_FILE_NOT_FOUND)
            return FALSE;
        Debug_Info_Error("Movie file missing, skipped: %s%s", movie_name_fixed, c_branch);
        return -1;
    }
""")


def patch_flight(src):
    display, dx11 = src / "Mod_Display.cpp", src / "Display_DX11_Functions.cpp"
    replace(src / "dllmain.cpp", '#include "modifications.h"\n', '#include "modifications.h"\n#include "FlightLayer.h"\n')
    replace(src / "dllmain.cpp", "    WC4W_Setup();\n", "    WC4W_Setup();\n    InstallFlightText();\n")
    keyboard = src / "Mod_Keyboard.cpp"
    replace(keyboard, '#include "input_config.h"\n', '#include "input_config.h"\n#include "FlightLayer.h"\n')
    replace(keyboard, "    wc4_draw_text_to_buff(p_toBuff, x, y, unk1, text_buff, p_pal_offsets);\n",
            "    DrawCommMenuRow(p_toBuff, x, y, unk1, text_buff, p_pal_offsets);\n")
    replace(display, '#include "modifications.h"\n', '#include "modifications.h"\n#include "FlightLayer.h"\n')
    clear = "        memset(pbuffer_space_2D, 0xFF, buffer_space_2D_pitch * GUI_HEIGHT);\n"
    replace(display, clear, clear + "    BeginFlightText();\n")
    loop = "    wc4_mio_screen_loop(Arg1, Arg2, Arg3, Arg4, Arg5, Arg6);\n"
    replace(display, loop, "    BeginScreenText();\n" + loop + "    EndScreenText();\n")
    # The game's picture is copied to the screen here. Our copy has no English in it.
    begin = '        //Debug_Info("DXBlt - buffer provided");\n'
    replace(display, begin, begin + "    fBuff = (BYTE*)FilterGuiText(fBuff, fWidth, subY, subHeight);\n")
    for name in ("BYTE* LockSurface", "void Clear_GUI_Surface"):
        replace(display, f"static {name}() {{\n", f"static {name}() {{\n    HideGuiText();\n")
    vlc = src / "libvlc_Movies.cpp"
    replace(vlc, '#include "VlcFont.h"\n', '#include "VlcFont.h"\n#include "FlightLayer.h"\n')
    replace(vlc, "setMarqueeString(libvlc_marquee_Text, text)", "setMarqueeString(libvlc_marquee_Text, TranslateCaption(text))")
    replace(dx11, '#include "ChoiceText.h"\n', '#include "ChoiceText.h"\n#include "FlightLayer.h"\n')
    replace(dx11, "        PresentMovieChoices();\n",
            "        PresentMovieChoices();\n    if (present_type == PRESENT_TYPE::space)\n        PresentFlightText();\n"
            "    if (present_type == PRESENT_TYPE::gui)\n        PresentScreenText();\n")
    replace(dx11, "    ResetMovieChoices();\n", "    ResetMovieChoices();\n    ResetFlightText();\n")


def patch_input(src):
    mouse, display, rotation = (src / f"Mod_{name}.cpp" for name in ("Mouse", "Display", "ObjectRotation"))
    replace(mouse, '#include "configTools.h"\n', '#include "configTools.h"\n#include "RelativeMouse.h"\n')
    # Relative mode answers with the turn itself. The game's own values stay for throttle and roll.
    replace(mouse, """LONG* p_x_roll, LONG* p_y_throttle) {
""", """LONG* p_x_roll, LONG* p_y_throttle) {
    if (long turn_x, turn_y; wc::mouse::steer(&turn_x, &turn_y)) {
        LONG* turn = ((LONG**)p_ship_class)[61];
        *p_x_roll = turn_x;
        *p_y_throttle = turn_y;
        turn[4] = -turn_x;
        turn[3] = -turn_y;
        return;
    }
""")
    replace(display, '#include "modifications.h"\n', '#include "modifications.h"\n#include "RelativeMouse.h"\n#include "GameIme.h"\n')
    change = "    if (last_profile_type != current_pro_type) {\n"
    replace(display, change, change + "        wc::mouse::reset();\n")
    replace(display, "    case WM_ACTIVATEAPP:\n", "    case WM_ACTIVATEAPP:\n        wc::mouse::reset();\n")
    replace(display, "static BOOL Window_Setup(HWND hwnd) {\n", """static bool disable_ime = false;
static BOOL Window_Setup(HWND hwnd) {
    disable_ime = ConfigReadInt_InGame(L"WC4_ZH", L"DISABLE_IME", 1) == 1;
    wc::applyGameIme(hwnd, disable_ime);
""")
    replace(display, "    case WM_SETFOCUS:\n", """    case WM_INPUTLANGCHANGE:
        wc::applyGameIme(hwnd, disable_ime);
        break;
    case WM_SETFOCUS:
        wc::applyGameIme(hwnd, disable_ime);
""")
    # Small turns add up without changing the player's ini or other ships.
    replace(rotation, '#include "configTools.h"\n', '#include "configTools.h"\n#include "RelativeMouse.h"\n')
    replace(rotation, "if (player_matrix_enabled && (void*)(obj_struct[2]) == *pp_wc4_player_obj_struct)",
            "if ((void*)(obj_struct[2]) == *pp_wc4_player_obj_struct &&\n"
            "        (player_matrix_enabled || (*p_wc4_controller_mouse && wc::mouse::relative())))")


def main():
    for repo, commit in PINS.items():
        if git(repo, "rev-parse", "HEAD").strip() != commit or git(repo, "status", "--porcelain"):
            raise SystemExit(f"references/{repo} 必須是未修改的 {commit}")
    config = json.loads((ROOT / "config/typography.json").read_text("utf-8"))
    font, style = Path(config["font"]), config["roles"]["subtitle"]
    if hashlib.sha256(font.read_bytes()).hexdigest() != config["sha256"]:
        raise SystemExit(f"字型雜湊不符：{font}")

    src = OUT / "src"
    if src.exists():
        shutil.rmtree(src)
    shutil.copytree(REF / "wc4enh/wc4w_en", src)
    for folder in ("text", "input"):
        for path in (ROOT / "src" / folder).iterdir():
            shutil.copyfile(path, src / path.name)
    quote = json.dumps
    font_file = f"{FONT_DIR}/{font.name}".replace("/", "\\")
    # VLC sizes text as a whole fraction of the picture height.
    fraction = config["reference_height"] // style["size"]
    (src / "vlc_font_config.h").write_text(f"""#pragma once
constexpr wchar_t vlcFontFile[] = L{quote(font_file)};
constexpr wchar_t vlcFontFamily[] = L{quote(config["family"])};
#define VLC_FONT_OPTIONS {quote("--freetype-font=" + config["family"])}, "--freetype-rel-fontsize={fraction}"
""", "ascii")
    replace(src / "libvlc_Common.cpp", "\nVLC::Instance vlc_instance = VLC::Instance(0, nullptr);\n", """
#include "vlc_font_config.h"
static const char* const vlc_options[] = { VLC_FONT_OPTIONS };
VLC::Instance vlc_instance = VLC::Instance(_countof(vlc_options), vlc_options);
""")
    replace(src / "libvlc_Movies.cpp", '#include "libvlc_Movies.h"\n', '#include "libvlc_Movies.h"\n#include "VlcFont.h"\n')
    replace(src / "libvlc_Movies.cpp", """    //Debug_Info("LibVlc_Movie: Create Start");
    Set_Movie_Settings();
""", """    //Debug_Info("LibVlc_Movie: Create Start");
    static bool font_checked = false;
    if (!font_checked && !InstallVlcFont())
        Debug_Info_Error("Chinese subtitle font not loaded, using a system font");
    font_checked = true;
    Set_Movie_Settings();
""")

    (src / "ChoiceTable.h").write_text(choices.header(stage_game.COPY, config, font_file), "ascii")
    (src / "FlightTable.h").write_text(flight.header(stage_game.COPY, config, font_file), "ascii")
    patch_choices(src)
    patch_missing(src)
    patch_flight(src)
    patch_input(src)
    controller_ui.localize(src)

    sdk = REF / "vlc-3.0.21/sdk"
    vswhere = Path("C:/Program Files (x86)/Microsoft Visual Studio/Installer/vswhere.exe")
    vs = subprocess.run([vswhere, "-latest", "-products", "*", "-property", "installationPath"],
                        check=True, capture_output=True, text=True).stdout.strip()
    libs = " ".join(f"{lib}.lib" for lib in LIBS)
    checks = "".join(f"""cl /nologo /std:c++17 /EHsc /MT /Fo"{OUT}\\{name}.obj" /Fe"{OUT}\\{name}.exe" "{ROOT}\\tools\\{name}.cpp" || exit /b 1
"{OUT}\\{name}.exe" || exit /b 1
""" for name in ("check_choice", "check_flight"))
    # Flags follow upstream's "Release DVD". /sdl is required: it clears pointer
    # members that upstream leaves uninitialised, and without it the game crashes.
    (OUT / "build.cmd").write_text(f"""@echo off
call "{vs}\\VC\\Auxiliary\\Build\\vcvars32.bat" -vcvars_ver=14.44 >nul || exit /b 1
{checks}cd /d "{src}" || exit /b 1
rc /nologo /c1252 joystick_config.rc || exit /b 1
rc /nologo /c1252 version.rc || exit /b 1
cl /nologo /MP /std:c++17 /source-charset:windows-1252 /EHsc /sdl /O2 /Oi /Gy /GL /MD /LD /permissive- /D_SILENCE_EXPERIMENTAL_COROUTINE_DEPRECATION_WARNINGS /DVERSION_WC4_DVD /DWIN32 /DNDEBUG /DWC4WEN_EXPORTS /D_WINDOWS /D_USRDLL /DUNICODE /D_UNICODE /I"{sdk}\\include" /I"{REF}\\libvlcpp" *.cpp joystick_config.res version.res /link /LIBPATH:"{sdk}\\lib" /DEF:exports.def /OUT:dwrap.dll /SUBSYSTEM:WINDOWS /SAFESEH:NO /LTCG /OPT:REF /OPT:ICF {libs} || exit /b 1
""", "ascii")
    subprocess.run(["cmd", "/c", OUT / "build.cmd"], check=True)
    controller_ui.verify(src / "dwrap.dll")

    if not stage_game.COPY.exists():
        raise SystemExit("建置完成；請先執行 stage_game.py 建立遊戲副本")
    backup = OUT / "dwrap.original.dll"
    if not backup.exists():
        shutil.copyfile(stage_game.COPY / "dwrap.dll", backup)
    shutil.copyfile(src / "dwrap.dll", stage_game.COPY / "dwrap.dll")
    fonts = stage_game.COPY / FONT_DIR
    fonts.mkdir(parents=True, exist_ok=True)
    shutil.copyfile(font, fonts / font.name)
    for notice in config["notices"]:
        shutil.copyfile(ROOT / "licenses/fonts" / notice, fonts / notice)
    print(f"已放入 {stage_game.COPY}")


if __name__ == "__main__":
    main()

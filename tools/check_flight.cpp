// Radio, menu and caption-background rules. Built and run by build_patch.py.
#include "../src/text/FlightText.h"
#include "../src/text/GuiLayer.h"
#include "../src/input/RelativeMouse.h"
#include <cstdio>
#include <string>

using namespace wc::flight;
constexpr Entry entries[] = {
    {Group::Radio, "roger that.", L"\u6536\u5230\u3002"},
    {Group::Notice, "autopilot not allowed", L"\u7121\u6cd5"},
    {Group::Menu, "return to base", L"\u8fd4\u822a"},
    {Group::Screen, "low", L"\u4f4e"},
    {Group::Gui, "decoys", L"\u8a98"},
    {Group::Gui, "yes", L"\u662f"},
    {Group::Gui, "tachyon", L"\u8d85"},
    {Group::Gui, "tractor", L"\u5f15"},
    {Group::Gui, "leech()", L"\u70ae"},
    {Group::Gui, "leech", L"\u5f48"},
    {Group::Gui, "kills:", L"\u64ca"},
    {Group::Gui, "until", L"\u8b93"},
    {Group::Name, "maniac", L"\u72c2\u4eba"},
};

int checkMouse() {
    wc::mouse::RelativeMouse mouse;
    int failed = 0;
    auto expect = [&](const char* what, bool ok) {
        if (!ok) std::printf("mouse: %s\n", what), ++failed;
    };
    auto move = [&](int x, int y, unsigned time, unsigned ticks = 4, int gain = 100, bool invert = false) {
        return mouse.sample(1440 + x, 847 + y, 1440, 847, time, ticks, gain, invert);
    };
    auto still = [](wc::mouse::Turn t) { return t.x == 0 && t.y == 0; };
    expect("first position is not a turn", still(move(500, 300, 0)));
    auto turn = move(1, -1, 16);
    expect("one pixel", turn.x == 12 && turn.y == -12);
    expect("stops at once", still(move(0, 0, 32)));
    turn = move(-1, 1, 48, 4, 100, true);
    expect("inverted", turn.x == -12 && turn.y == -12);
    turn = move(1200, -500, 64);
    expect("the ship's limit", turn.x == 256 && turn.y == -256 && still(move(0, 0, 80)));
    expect("frame time", move(5, 0, 96, 10).x * 10 == move(5, 0, 112, 4).x * 4);
    expect("sensitivity", move(1, 0, 128, 4, 25).x == 3 && move(1, 0, 144, 4, 200).x == 24);
    expect("no time or a stall", still(move(5, 5, 160, 0)) && still(move(100, 100, 400)));
    mouse.reset();
    expect("after a menu", still(move(100, 100, 416)));
    return failed;
}

int main() {
    const Table table(entries);
    int failed = checkMouse();
    auto same = [&](const char* what, const std::wstring& got, const wchar_t* expected) {
        if (got == expected) return;
        std::printf("flight: %s\n", what);
        ++failed;
    };
    same("line", table.radio("Maniac: Roger that. "), L"\u72c2\u4eba\uff1a\u6536\u5230\u3002");
    same("unknown speaker", table.radio("Tex: Roger  that."), L"Tex\uff1a\u6536\u5230\u3002");
    same("unknown line", table.radio("Maniac: Hello."), L"");
    same("notice", table.radio("Autopilot Not Allowed"), L"\u7121\u6cd5");
    same("command", table.menu("3 Return to base"), L"3 \u8fd4\u822a");
    same("contact", table.menu("1 Maniac"), L"1 \u72c2\u4eba");
    same("heading", table.menu("Maniac"), L"\u72c2\u4eba");
    same("scrambled menu", table.menu("3 Sfuvso"), L"");
    same("setting", table.screen("Low"), L"\u4f4e");
    same("key name", table.screen("F1"), L"");
    same("empty", table.menu(""), L"");

    same("label and number", table.gui("Decoys: 24"), L"\u8a98\uff1a24");
    same("label and word", table.gui("Decoys: Yes"), L"\u8a98\uff1a\u662f");
    same("label with its colon", table.gui("Kills: 12"), L"\u64ca\uff1a12");
    same("list", table.gui("Tachyon(2), Tractor"), L"\u8d85 \u00d72\u3001\u5f15");
    same("gun and missile", table.gui("Leech(5), Tractor"), L"\u70ae \u00d75\u3001\u5f15");
    same("missile", table.gui("Leech"), L"\u5f48");
    {
        const auto lines = wrap(L"\u4e00\u4e8c\u4e09\u56db\uff0c\u4e94\u300c\u516d\u4e03 NAV 12", 4.f);
        auto line = [&](size_t i) { return i < lines.size() ? lines[i] : std::wstring(); };
        same("no comma first", line(0), L"\u4e00\u4e8c\u4e09");
        same("no bracket last", line(1), L"\u56db\uff0c\u4e94");
        same("words stay whole", line(2), L"\u300c\u516d\u4e03 ");
        same("last line", line(3), L"NAV 12");
        const auto even = wrap(std::wstring(21, L'\u4e00'), 20.f);
        if (even.size() != 2 || even.back().size() < 4) { std::puts("wrap: lonely last word"); ++failed; }
    }
    same("number after", table.gui("Until 8000"), L"\u8b93 8000");
    same("coordinates", table.gui("Until 12.-3.4"), L"\u8b93 12.-3.4");
    same("a full stop is no number", table.gui("Nobody knows."), L"");
    same("player text", table.gui("my save, 3"), L"");
    same("trailing space", table.gui("Yes  "), L"\u662f");

    {
        // Background 1, English ink 5, pointer 9.
        static wc::gui::Layer layer;
        static unsigned char game[wc::gui::W * wc::gui::H];
        std::memset(game, 1, sizeof game);
        auto at = [](long x, long y) { return size_t(y * wc::gui::W + x); };
        auto put = [&](long x, long y, int color, const wchar_t* text = L"x") {
            wc::gui::Item item;
            item.x = x; item.y = y;
            item.left = x - 2; item.top = y - 2; item.w = 24; item.h = 14;
            item.text = text;
            layer.add(game, item, [&] { for (int i = 0; i < 10; ++i) game[at(x + i, y + 5)] = (unsigned char)color; });
        };
        auto check = [&](const char* what, bool good) { if (!good) { std::printf("gui: %s\n", what); ++failed; } };
        put(100, 100, 5);
        const unsigned char* shown = layer.present(game, 0, 480);
        check("English stays in the game's picture", game[at(100, 105)] == 5);
        check("English is not shown", shown != game && shown[at(100, 105)] == 1);
        game[at(103, 105)] = game[at(115, 105)] = 9; // on the text, and beside it
        shown = layer.present(game, 0, 480);
        check("pointer", shown[at(103, 105)] == 9 && layer.top[at(103, 105)] && layer.top[at(115, 105)] &&
                             !layer.top[at(104, 105)] && layer.list()[0].shown);
        game[at(103, 105)] = 5; game[at(115, 105)] = 1;
        put(100, 100, 6); // highlighted, on the same background
        shown = layer.present(game, 0, 480);
        check("redrawn", layer.list().size() == 1 && layer.list()[0].ink == 6 && shown[at(100, 105)] == 1);
        put(112, 100, 7); // the space of the first text reaches below this one
        shown = layer.present(game, 0, 480);
        check("neighbours", shown[at(115, 105)] == 1 && !layer.top[at(115, 105)]);
        std::memset(game, 1, sizeof game);
        put(100, 100, 5);
        std::memset(game, 1, sizeof game);
        put(102, 100, 5, L"y"); // another text, mostly on the same pixels
        layer.present(game, 0, 480);
        check("replaced", !layer.list()[layer.list().size() - 2].shown && layer.list().back().shown);
        layer.clear();
        std::memset(game, 1, sizeof game);
        put(101, 101, 0); // drop shadow
        put(100, 100, 5);
        shown = layer.present(game, 0, 480);
        check("shadow", layer.list().size() == 1 && layer.list()[0].ink == 5 && layer.list()[0].x == 100 &&
                            shown[at(100, 105)] == 1 && shown[at(110, 106)] == 1);
        put(101, 101, 0);
        put(100, 100, 6);
        shown = layer.present(game, 0, 480);
        check("shadow redrawn", layer.list().size() == 1 && shown[at(100, 105)] == 1 && shown[at(110, 106)] == 1);
        std::memset(game, 0, sizeof game); // another screen, as black as the shadow
        check("shadow on black", layer.present(game, 0, 480) == game && !layer.top[at(110, 106)]);
        std::memset(game, 1, sizeof game);
        layer.clear();
        put(100, 100, 5);
        std::memset(game, 2, sizeof game);
        check("painted over", layer.present(game, 0, 480) == game && !layer.list()[0].shown);
        put(-5, 474, 5);
        put(636, 474, 5);
        layer.present(game, 0, 480);
        check("edges", layer.list().size() == 3);
        layer.clear();
        std::memset(game, 1, sizeof game);
        put(100, 100, 5);
        layer.present(game, 0, 480);
        std::memset(game, 5, sizeof game); // another screen, with a wall in the colour of the text
        for (int i = 0; i < 24; i += 3) game[at(98 + i, 104)] = game[at(98 + i, 105)] = 8;
        check("wall", layer.present(game, 0, 480) == game && !layer.list()[0].shown);
        layer.clear();
        std::memset(game, 1, sizeof game);
        {
            wc::gui::Item item;
            item.x = item.left = 50; item.y = item.top = 32; item.w = 8; item.h = 12;
            item.text = L"a whole line";
            item.letter = true;
            layer.add(game, item, [&] { for (int i = 0; i < 6; ++i) game[at(51 + i, 38)] = 5; });
        }
        put(100, 100, 5);
        layer.present(game, 0, 480);
        check("letter", layer.list().size() == 2 && layer.list()[0].shown);
        layer.dropLetters();
        check("letters dropped", layer.list().size() == 1 && layer.list()[0].x == 100 && layer.present(game, 0, 480) != game);
        layer.clear();
        put(-5, 474, 5);
        put(636, 474, 5);
        put(300, 474, 5);
        layer.setText(-5, 474, L"longer");
        check("typed text", layer.list()[0].text == L"longer" && layer.list()[1].text == L"x");
    }

    static unsigned char image[480 * 700];
    std::memset(image, 7, sizeof image);
    static Underlay underlay;
    underlay.capture(image, 700, 100, 120);
    std::memset(image + 95 * 700, 9, 40 * 700); // the panel, and HUD art beyond it
    underlay.restore(image, 110);
    if (image[100 * 700] != 7 || image[120 * 700 + 639] != 7 || image[99 * 700] != 9 || image[121 * 700] != 9 ||
        image[110 * 700 + 640] != 9) {
        std::puts("flight: caption background");
        ++failed;
    }
    underlay.capture(image, 700, 100, 480); // outside the picture
    if (underlay.source) { std::puts("flight: bounds"); ++failed; }
    return failed;
}

// Radio, menu and caption-background rules. Built and run by build_patch.py.
#include "../src/text/FlightText.h"
#include <cstdio>
#include <string>

using namespace wc::flight;
constexpr Entry entries[] = {
    {Group::Radio, "roger that.", L"\u6536\u5230\u3002"},
    {Group::Notice, "autopilot not allowed", L"\u7121\u6cd5"},
    {Group::Menu, "return to base", L"\u8fd4\u822a"},
    {Group::Screen, "low", L"\u4f4e"},
    {Group::Name, "maniac", L"\u72c2\u4eba"},
};

int main() {
    const Table table(entries);
    int failed = 0;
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

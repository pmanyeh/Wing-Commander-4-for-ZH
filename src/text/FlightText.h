#pragma once
#include <map>
#include <string>
#include <string_view>
#include <vector>
#include <cstring>

namespace wc::flight {
enum class Group { Radio, Notice, Menu, Name, Screen };
struct Entry { Group group; const char* en; const wchar_t* zh; };

// Same rule as normalize() in tools/flight.py.
inline std::string normalize(std::string_view raw) {
    std::string key;
    bool gap = false;
    for (unsigned char c : raw) {
        if (c == ' ' || c == '\r' || c == '\n' || c == '\t') {
            gap = !key.empty();
            continue;
        }
        if (gap) key.push_back(' ');
        gap = false;
        key.push_back(char(c >= 'A' && c <= 'Z' ? c + 32 : c));
    }
    return key;
}

class Table {
    std::map<std::pair<Group, std::string>, const wchar_t*> index;

    const wchar_t* find(Group group, std::string_view text) const {
        auto it = index.find({group, normalize(text)});
        return it == index.end() ? nullptr : it->second;
    }
public:
    template<size_t N> explicit Table(const Entry (&entries)[N]) {
        for (auto& e : entries) index.emplace(std::pair(e.group, std::string(e.en)), e.zh);
    }

    std::wstring name(std::string_view raw) const {
        if (auto zh = find(Group::Name, raw)) return zh;
        return std::wstring(raw.begin(), raw.end());
    }

    // The game sends "Speaker: line", or a bare notice. Empty means keep the original.
    std::wstring radio(std::string_view raw) const {
        if (auto notice = find(Group::Notice, raw)) return notice;
        const size_t colon = raw.find(':');
        if (colon == raw.npos || !colon) return {};
        auto line = find(Group::Radio, raw.substr(colon + 1));
        return line ? name(raw.substr(0, colon)) + L"\uFF1A" + line : std::wstring();
    }

    // Settings, help and defeat screens.
    std::wstring screen(std::string_view raw) const {
        auto zh = find(Group::Screen, raw);
        return zh ? zh : std::wstring();
    }

    // Rows are "%d %s": a command, or somebody to call. The heading is a bare name.
    std::wstring menu(std::string_view raw) const {
        if (auto who = find(Group::Name, raw)) return who;
        size_t digits = 0;
        while (digits < raw.size() && raw[digits] >= '0' && raw[digits] <= '9') ++digits;
        if (!digits || digits >= raw.size() || raw[digits] != ' ') return {};
        const auto item = raw.substr(digits + 1);
        auto zh = find(Group::Menu, item);
        if (!zh) zh = find(Group::Name, item);
        return zh ? std::wstring(raw.begin(), raw.begin() + digits + 1) + zh : std::wstring();
    }
};

// The game first copies the HUD under the caption, then blends a panel over
// it. Keep those rows so a translated caption can remove the native panel.
struct Underlay {
    unsigned char* source = nullptr;
    long pitch = 0, first = 0, last = 0;
    unsigned char rows[48][640];

    void capture(unsigned char* image, long stride, long top, long bottom) {
        source = nullptr;
        if (!image || stride < 640 || top < 0 || bottom >= 480 || top > bottom || bottom - top >= 48) return;
        first = top; last = bottom; pitch = stride;
        for (long y = first; y <= last; ++y) std::memcpy(rows[y - first], image + y * pitch, 640);
        source = image;
    }
    void restore(unsigned char* image, long y) {
        if (source && source == image && y >= first && y <= last)
            for (long i = first; i <= last; ++i) std::memcpy(source + i * pitch, rows[i - first], 640);
        source = nullptr;
    }
};
}

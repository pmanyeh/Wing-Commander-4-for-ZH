#pragma once
#include <map>
#include <string>
#include <string_view>
#include <vector>
#include <cstring>

namespace wc::flight {
enum class Group { Radio, Notice, Menu, Name, Screen, Gui };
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

// Width of a character in ems, close enough for breaking lines.
inline float units(wchar_t c) { return c >= 128 ? 1.f : .62f; }

inline std::vector<std::wstring> wrap(const std::wstring& text, float width, int spare = 3) {
    static const std::wstring closing = L"\uFF0C\u3002\u3001\uFF1A\uFF1B\uFF01\uFF1F\u300D\uFF09\u2026", opening = L"\u300C\uFF08";
    auto ascii = [](wchar_t c) { return c > L' ' && c < 128; };
    auto breaks = [&](size_t at) { // may a line start with text[at]?
        return closing.find(text[at]) == closing.npos && opening.find(text[at - 1]) == opening.npos &&
               !(ascii(text[at]) && ascii(text[at - 1]));
    };
    std::vector<std::wstring> lines;
    for (size_t start = 0; start < text.size();) {
        size_t end = start;
        for (float used = 0; end < text.size() && used + units(text[end]) <= width; ++end) used += units(text[end]);
        if (end < text.size()) {
            size_t good = end;
            while (good > start + 1 && !breaks(good)) --good;
            if (good > start + 1) end = good;
        }
        if (end == start) ++end;
        lines.push_back(text.substr(start, end - start));
        start = end;
        while (start < text.size() && text[start] == L' ') ++start;
    }
    // Do not leave a word of one or two characters alone on the last line.
    if (lines.size() > 1 && lines.back().size() < 4 && width > 12 && spare) {
        auto better = wrap(text, width - 1, spare - 1);
        if (better.size() == lines.size()) return better;
    }
    return lines;
}

class Table {
    std::map<std::pair<Group, std::string>, const wchar_t*> index;

    const wchar_t* find(Group group, std::string_view text) const {
        auto it = index.find({group, normalize(text)});
        return it == index.end() ? nullptr : it->second;
    }

    static std::wstring wide(std::string_view raw) { return std::wstring(raw.begin(), raw.end()); }

    // "Plasma(2), Tachyon(2)": translate the names and keep the counts.
    std::wstring values(std::string_view raw) const {
        while (!raw.empty() && raw.front() == ' ') raw.remove_prefix(1);
        if (auto zh = find(Group::Gui, raw)) return zh;
        std::wstring result;
        while (true) {
            const size_t comma = raw.find(", ");
            auto item = raw.substr(0, comma);
            const size_t count = item.find('(');
            // "leech()" is a gun, "leech" a missile.
            auto zh = count == item.npos ? nullptr : find(Group::Gui, std::string(item.substr(0, count)) + "()");
            if (!zh) zh = find(Group::Gui, item.substr(0, count));
            result += zh ? zh + (count == item.npos ? std::wstring() : L" \u00D7" + wide(item.substr(count + 1, item.find(')') - count - 1)))
                         : wide(item);
            if (comma == raw.npos) return result;
            result += zh ? L"\u3001" : L", ";
            raw.remove_prefix(comma + 2);
        }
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

    // Everything between the missions. Lines are plain text, "Label: value",
    // or a sentence with a number at one end.
    std::wstring gui(std::string_view raw) const {
        while (!raw.empty() && raw.back() == ' ') raw.remove_suffix(1);
        while (!raw.empty() && raw.front() == ' ') raw.remove_prefix(1);
        if (raw.empty()) return {};
        if (auto zh = find(Group::Gui, raw)) return zh;
        for (size_t colon = raw.find(':'); colon != raw.npos; colon = raw.find(':', colon + 1)) {
            auto label = find(Group::Gui, raw.substr(0, colon + 1));
            if (!label) label = find(Group::Gui, raw.substr(0, colon));
            if (!label) continue;
            std::wstring head = label;
            while (!head.empty() && (head.back() == L'\uFF1A' || head.back() == L':')) head.pop_back();
            return head + L"\uFF1A" + values(raw.substr(colon + 1));
        }
        const auto digit = [](char c) { return c >= '0' && c <= '9'; };
        size_t head = 0, tail = raw.size();
        while (head < raw.size() && digit(raw[head])) ++head;
        while (tail > 0 && (digit(raw[tail - 1]) || raw[tail - 1] == '.' || raw[tail - 1] == '-')) --tail; // 12, or 1.-2.3
        if (head && head < raw.size() && raw[head] == ' ') {
            auto rest = raw.substr(head + 1);
            auto zh = find(Group::Gui, rest);
            if (!zh && rest.back() == '.') zh = find(Group::Gui, rest.substr(0, rest.size() - 1));
            if (zh) return wide(raw.substr(0, head)) + L' ' + zh;
        }
        if (tail && tail < raw.size() && raw[tail - 1] == ' ')
            if (auto zh = find(Group::Gui, raw.substr(0, tail - 1))) return zh + (L' ' + wide(raw.substr(tail)));
        const auto list = values(raw);
        return list == wide(raw) ? std::wstring() : list;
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

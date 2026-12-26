#pragma once
#include <algorithm>
#include <cstdint>
#include <cstdlib>
#include <string>
#include <vector>

namespace wc::gui {
constexpr long W = 640, H = 480;

// One line the game drew into its picture, and the pixels around it.
struct Item {
    const uint8_t* image = nullptr;      // the picture it was drawn into
    long x = 0, y = 0;                   // origin of the English text
    long width = 0, height = 0;          // size of the English text
    long left = 0, top = 0, w = 0, h = 0; // area that the pixels cover
    std::vector<uint8_t> before, after;
    std::wstring text;                   // may be empty: only take the English away
    uint8_t ink = 0;                     // palette index of the text
    float size = 0;                      // in pixels of the game's picture
    float anchor = 0;                    // 0, .5 or 1: keep the left, middle or right of the English text
    float shift = 0, drop = 0;           // then move it to the right, and down
    long shadowX = -1, shadowY = -1;     // origin of its drop shadow, if it has one
    bool letter = false;                 // one letter of the orders that carries a whole line
    bool shown = false;
};

// The game keeps drawing English into its own picture. We remember what each
// line changed, and take it out again only in the copy that goes to the screen.
// So the game stays in charge: when it paints over a line, or puts the pointer
// on it, the picture itself says so.
class Layer {
    std::vector<Item> items;
    uint8_t output[W * H];
    bool covered[W * H];

    static bool inked(const Item& i, size_t n) { return i.before[n] != i.after[n]; }

    // Some lists have rows closer than our smallest size.
    void fit() {
        for (Item& a : items) {
            if (!a.shown || a.text.empty()) continue;
            for (const Item& b : items) {
                const long step = b.y - a.y;
                if (&a == &b || !b.shown || b.text.empty() || step < 6 || step >= a.size ||
                    b.left >= a.left + a.w || a.left >= b.left + b.w) continue;
                a.size = float(step);
            }
        }
        // One size for a whole list: the last row has nobody below it.
        for (Item& a : items)
            for (const Item& b : items)
                if (a.shown && b.shown && a.x == b.x && a.y > b.y && a.y - b.y < 2 * a.height && b.size < a.size &&
                    a.height == b.height) a.size = b.size;
    }

    // Makes shadow a part of the item that was drawn right after it.
    static void merge(const Item& shadow, Item& item) {
        const long left = (std::min)(shadow.left, item.left), top = (std::min)(shadow.top, item.top);
        const long w = (std::max)(shadow.left + shadow.w, item.left + item.w) - left;
        const long h = (std::max)(shadow.top + shadow.h, item.top + item.h) - top;
        std::vector<uint8_t> before(size_t(w) * h), after(size_t(w) * h);
        // The corners belong to neither; the shadow and the text cover the rest.
        for (long r = 0; r < h; ++r) for (long c = 0; c < w; ++c) {
            auto in = [&](const Item& i) -> long {
                const long x = left + c - i.left, y = top + r - i.top;
                return x < 0 || y < 0 || x >= i.w || y >= i.h ? -1 : y * i.w + x;
            };
            const long s = in(shadow), t = in(item);
            const size_t n = size_t(r) * w + c;
            if (s < 0 && t < 0) {
                before[n] = after[n] = item.image[(top + r) * W + left + c];
                continue;
            }
            before[n] = s < 0 ? item.before[t] : shadow.before[s];
            after[n] = t < 0 ? shadow.after[s] : item.after[t];
        }
        item.shadowX = shadow.x;
        item.shadowY = shadow.y;
        item.left = left; item.top = top; item.w = w; item.h = h;
        item.before = std::move(before);
        item.after = std::move(after);
    }
public:
    bool visible = false;
    bool top[W * H]{};                   // pixels that belong above our text

    const std::vector<Item>& list() const { return items; }
    const uint8_t* picture() const { return output; }
    void setText(long x, long y, const std::wstring& text) {
        for (Item& i : items) if (i.x == x && i.y == y) i.text = text;
    }
    void clear() { items.clear(); visible = false; }
    // The orders are over. A dozen pixels are too few to look for on later screens.
    void dropLetters() {
        items.erase(std::remove_if(items.begin(), items.end(), [](const Item& i) { return i.letter; }), items.end());
    }

    // draw() puts the English into image.
    template<class Draw> bool add(uint8_t* image, Item item, Draw draw) {
        item.image = image;
        item.w = (std::min)(W, item.left + item.w);
        item.h = (std::min)(H, item.top + item.h);
        item.left = (std::max)(0L, item.left);
        item.top = (std::max)(0L, item.top);
        item.w -= item.left;
        item.h -= item.top;
        if (item.w <= 0 || item.h <= 0) { draw(); return false; }
        // The same place again: a new colour or value, without a new background.
        for (size_t k = items.size(); k-- > 0;) {
            Item& old = items[k];
            if (old.image != image || ((old.x != item.x || old.y != item.y) &&
                                       (old.shadowX != item.x || old.shadowY != item.y))) continue;
            for (long r = 0, n = 0; r < old.h; ++r) for (long c = 0; c < old.w; ++c, ++n) {
                uint8_t& p = image[(old.top + r) * W + old.left + c];
                if (inked(old, n) && p == old.after[n]) p = old.before[n];
            }
            items.erase(items.begin() + k);
        }
        auto read = [&](std::vector<uint8_t>& to) {
            to.resize(size_t(item.w) * item.h);
            for (long r = 0; r < item.h; ++r)
                std::copy_n(image + (item.top + r) * W + item.left, item.w, to.data() + r * item.w);
        };
        read(item.before);
        draw();
        read(item.after);
        unsigned count[256]{};
        for (size_t n = 0; n < item.after.size(); ++n) if (inked(item, n)) ++count[item.after[n]];
        const auto most = std::max_element(count, count + 256);
        if (!*most) return false; // clipped away
        item.ink = uint8_t(most - count);
        if (items.size() >= 1000) { // forget what has been painted over
            auto gone = std::find_if(items.begin(), items.end(), [](const Item& i) { return !i.shown; });
            items.erase(gone == items.end() ? items.begin() : gone);
        }
        // The game's drop shadow is the same text, a step aside. Ours has an outline.
        // Alone, black pixels would seem to be there on any black background.
        if (!items.empty() && !item.text.empty()) {
            const Item& last = items.back();
            const long dx = std::abs(last.x - item.x), dy = std::abs(last.y - item.y);
            if (last.image == image && last.text == item.text && dx <= 2 && dy <= 2) {
                merge(last, item);
                items.pop_back();
            }
        }
        items.push_back(std::move(item));
        return true;
    }

    // Rows [first, last) are going to the screen. Returns the picture to show.
    const uint8_t* present(const uint8_t* image, long first, long last) {
        visible = true;
        first = (std::max)(0L, first);
        last = (std::min)(H, last);
        if (first >= last) return image;
        auto touched = [&](const Item& i) { return i.top < last && i.top + i.h > first; };
        std::fill(top + first * W, top + last * W, false);
        if (items.empty()) return image;
        std::copy(image, image + W * H, output);
        std::fill(covered, std::end(covered), false);
        auto each = [&](auto& i, auto act) {
            for (long r = 0, n = 0; r < i.h; ++r) for (long c = 0; c < i.w; ++c, ++n)
                act(size_t((i.top + r) * W + i.left + c), size_t(n));
        };
        // Take the lines off again, last one first. Two lines on the same row
        // share many pixels, so an older one can only be judged without the newer.
        bool any = false;
        for (size_t k = items.size(); k-- > 0;) {
            Item& i = items[k];
            size_t ink = 0, left = 0, around = 0, same = 0;
            if (i.image == image)
                each(i, [&](size_t p, size_t n) {
                    if (i.after[n] != i.ink) { ++around; same += output[p] == i.ink; }
                    else if (inked(i, n)) { ++ink; left += output[p] == i.ink; }
                });
            // The pointer may hide a part. But where all is in that colour, it is a wall and not text.
            const bool there = ink && left * 2 >= ink &&
                               (!around || double(left) / ink - double(same) / around >= .25);
            if (touched(i)) i.shown = there; // the rest of the screen stays as it is
            if (!there) continue;
            any = true;
            each(i, [&](size_t p, size_t n) {
                if (inked(i, n) && output[p] == i.after[n]) { output[p] = i.before[n]; covered[p] = true; }
            });
        }
        if (!any) return image;
        for (const Item& i : items) {
            if (!i.shown || !touched(i)) continue;
            each(i, [&](size_t p, size_t n) {
                if (!covered[p] && image[p] != i.after[n] && long(p / W) >= first && long(p / W) < last) top[p] = true;
            });
        }
        fit();
        return output;
    }
};
}

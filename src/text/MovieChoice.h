#pragma once
#include <cstdint>
#include <cstring>

namespace wc {
enum class ChoiceStyle { Available, Selected, Unavailable };

// Offsets inside the dialogue choice object of wc4dvd.exe 3.0.1 (0x4598AD-0x459A41).
constexpr int choiceLocked = 0x50, choiceSelection = 0x58, choicePalette = 0x164;

// The two base draws pass the palette at +0x164. The highlight draw passes a
// different one, so never read the neighbouring fields from that call.
inline ChoiceStyle movieChoiceStyle(bool top, bool highlight, const unsigned char* palette) {
    if (highlight) return ChoiceStyle::Selected;
    std::int32_t locked, selection; // selection: 1 is the top line, 0 the bottom, -1 none
    std::memcpy(&locked, palette - choicePalette + choiceLocked, sizeof locked);
    std::memcpy(&selection, palette - choicePalette + choiceSelection, sizeof selection);
    // A locked choice was made on an earlier visit and cannot be changed.
    if (locked != 1 || (selection != 0 && selection != 1)) return ChoiceStyle::Available;
    return top == (selection == 1) ? ChoiceStyle::Selected : ChoiceStyle::Unavailable;
}
}

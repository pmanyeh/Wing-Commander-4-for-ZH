// Which style each dialogue choice gets. Built and run by build_patch.py.
#include "../src/text/MovieChoice.h"
#include <cstdio>
#include <initializer_list>

int main() {
    using wc::ChoiceStyle;
    unsigned char object[512]{};
    int failed = 0;
    auto check = [&](int locked, int selection, bool top, bool highlight, ChoiceStyle expected) {
        std::memcpy(object + wc::choiceLocked, &locked, 4);
        std::memcpy(object + wc::choiceSelection, &selection, 4);
        // A highlight call carries an unrelated palette: it must not be read.
        const unsigned char* palette = highlight ? nullptr : object + wc::choicePalette;
        if (wc::movieChoiceStyle(top, highlight, palette) != expected) {
            std::printf("choice: locked=%d selection=%d top=%d highlight=%d\n", locked, selection, top, highlight);
            ++failed;
        }
    };
    for (int selection : {-1, 0, 1})
        for (bool top : {true, false}) {
            check(0, selection, top, false, ChoiceStyle::Available);
            check(0, selection, top, true, ChoiceStyle::Selected);
        }
    check(1, 1, true, false, ChoiceStyle::Selected);
    check(1, 1, false, false, ChoiceStyle::Unavailable);
    check(1, 0, true, false, ChoiceStyle::Unavailable);
    check(1, 0, false, false, ChoiceStyle::Selected);
    check(1, -1, true, false, ChoiceStyle::Available);
    return failed;
}

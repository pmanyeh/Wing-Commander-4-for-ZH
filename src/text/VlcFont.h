#pragma once

// Adds zh-TW\fonts\<file> to the font list this process sees, so that VLC's
// text renderer can use it without the font being installed in Windows.
// Safe to call repeatedly; only the first call does the work.
// Returns false when the font is unavailable; VLC then picks a system font.
bool InstallVlcFont();

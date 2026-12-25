#pragma once

// Chinese dialogue choices, drawn over the movie at the final output size.
// The game keeps control of input, position and branching.

// Returns false when there is no translation or drawing failed; draw the original then.
bool DrawMovieChoice(const char* text, bool top, bool highlight, const unsigned char* palette, long movieHeight);
void ClearMovieChoices();
void PresentMovieChoices();
void ResetMovieChoices(); // before the D3D device goes away

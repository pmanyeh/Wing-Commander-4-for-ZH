#pragma once
#include "wc4w.h"

// Chinese radio captions and comm menu, drawn over the cockpit at output size.
void InstallFlightText();
void BeginFlightText();   // the 2D cockpit layer was just cleared
void PresentFlightText();
void ResetFlightText();   // before the D3D device goes away

// Called by the patch's comm menu, which has already picked the highlight palette.
void DrawCommMenuRow(DRAW_BUFFER_MAIN* buffer, DWORD x, DWORD y, DWORD font, char* text, BYTE* palette);

// Settings, help and defeat screens share one full-screen loop in the game.
void BeginScreenText();
void PresentScreenText();
void EndScreenText();

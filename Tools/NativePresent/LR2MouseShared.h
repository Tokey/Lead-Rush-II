// Shared memory between the presenter (LR2Present.cpp) and the mouse reader (LR2MouseReader.cpp).
#pragma once
#include <windows.h>

struct LR2MouseShared
{
    volatile LONG64 x, y;      // sum of the movement counts since the start
    volatile LONG64 time;      // performance counter of the last movement
    volatile LONG ready;       // 1 when the reader runs
    volatile LONG events;
};

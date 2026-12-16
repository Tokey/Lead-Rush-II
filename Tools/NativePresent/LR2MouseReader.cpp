// Lead Rush II mouse reader. Windows gives each program one raw mouse stream, and the game engine uses the game's. This small program
// reads the movement counts a second time, so the presenter can turn the view to the newest movement right before a picture is shown.
// It keeps no history, sees no buttons, no keys and no cursor, writes only the sums below, and ends together with the game.
#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <cstdlib>
#include <cstdio>
#include "LR2MouseShared.h"

static LR2MouseShared* s_out;

static LRESULT CALLBACK Proc(HWND h, UINT m, WPARAM w, LPARAM l)
{
    if (m == WM_INPUT)
    {
        RAWINPUT r;
        UINT size = sizeof r;
        if (GetRawInputData((HRAWINPUT)l, RID_INPUT, &r, &size, sizeof(RAWINPUTHEADER)) != (UINT)-1
            && r.header.dwType == RIM_TYPEMOUSE && !(r.data.mouse.usFlags & MOUSE_MOVE_ABSOLUTE) && (r.data.mouse.lLastX || r.data.mouse.lLastY))
        {
            InterlockedAdd64(&s_out->x, r.data.mouse.lLastX);
            InterlockedAdd64(&s_out->y, r.data.mouse.lLastY);
            LARGE_INTEGER t;
            QueryPerformanceCounter(&t);
            InterlockedExchange64(&s_out->time, t.QuadPart);
            InterlockedIncrement(&s_out->events);
        }
    }
    return DefWindowProcW(h, m, w, l);
}

int WINAPI wWinMain(HINSTANCE instance, HINSTANCE, LPWSTR arguments, int)
{
    DWORD pid = wcstoul(arguments, nullptr, 10);
    if (!pid) return 1;
    HANDLE game = OpenProcess(SYNCHRONIZE, FALSE, pid);
    wchar_t name[64];
    swprintf_s(name, L"Local\\LR2Mouse_%lu", pid);
    HANDLE map = OpenFileMappingW(FILE_MAP_ALL_ACCESS, FALSE, name);
    if (!game || !map) return 2;
    s_out = (LR2MouseShared*)MapViewOfFile(map, FILE_MAP_ALL_ACCESS, 0, 0, sizeof(LR2MouseShared));
    if (!s_out) return 3;

    WNDCLASSW c{};
    c.lpfnWndProc = Proc;
    c.hInstance = instance;
    c.lpszClassName = L"LR2MouseReader";
    RegisterClassW(&c);
    HWND window = CreateWindowExW(0, c.lpszClassName, L"", 0, 0, 0, 0, 0, HWND_MESSAGE, nullptr, instance, nullptr);
    RAWINPUTDEVICE d{ 1, 2, RIDEV_INPUTSINK, window };   // generic desktop, mouse
    if (!window || !RegisterRawInputDevices(&d, 1, sizeof d)) return 4;
    SetThreadPriority(GetCurrentThread(), THREAD_PRIORITY_TIME_CRITICAL);
    InterlockedExchange(&s_out->ready, 1);

    for (;;)
    {
        if (MsgWaitForMultipleObjects(1, &game, FALSE, INFINITE, QS_ALLINPUT) == WAIT_OBJECT_0) break;   // the game has ended
        MSG m;
        while (PeekMessageW(&m, nullptr, 0, 0, PM_REMOVE)) DispatchMessageW(&m);
    }
    InterlockedExchange(&s_out->ready, 0);
    return 0;
}

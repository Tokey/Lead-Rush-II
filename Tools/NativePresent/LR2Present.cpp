// Lead Rush II native presenter (B260 frame generation, B262 frame warp, B261 NVIDIA Reflex).
//
// The game renders R pictures a second. This plugin owns a second swap chain that lies on top of the game's window and shows one
// picture per refresh of the display: the newest rendered picture, carried on along its motion vectors (frame generation) and turned
// to the newest mouse movement (frame warp). Nothing is held back for it: the pictures between two rendered ones are predicted from the
// older one, so the generated pictures add no delay, and the turn of the view is newer than the rendered picture itself.
//
// Threads: Unity's main thread calls the LR2P_ functions, its render thread calls OnRenderEvent, and one thread of this file shows the
// pictures. A picture set (colour, HUD, motion) is written by the game, then read here on a compute queue of its own.
//
// Build: build.bat in this folder (Visual Studio 2022 or newer). No third-party code.
#define WIN32_LEAN_AND_MEAN
#define NOMINMAX
#include <windows.h>
#include <d3d12.h>
#include <dxgi1_6.h>
#include <dcomp.h>
#include <dwmapi.h>
#include <wrl/client.h>
#include <algorithm>
#include <atomic>
#include <cmath>
#include <cstdarg>
#include <cstdint>
#include <cstdio>
#include <cstring>
#include <mutex>
#include <string>
#include <thread>
#include <vector>
#include "IUnityInterface.h"
#include "IUnityGraphics.h"
#include "IUnityGraphicsD3D12.h"
#include "IUnityLog.h"
#include "LR2MouseShared.h"
#include "LR2PresentWarp.h"
#include "LR2PresentTile.h"
#include "LR2PresentNeighbour.h"

using Microsoft::WRL::ComPtr;

#pragma pack(push, 8)
struct LR2Config
{
    int32_t width, height;
    int32_t factor;        // pictures shown per rendered one at most, 1 to 4
    int32_t warp;          // 1: turn the picture to the newest mouse movement
    int32_t hdr;           // 1: HDR10 (the colour sets hold PQ values)
    int32_t debug;         // 1: colour the places that had to be filled
    int32_t mouse;         // 1: start the mouse reader (warp without it only carries on the last turn)
    int32_t slots;         // picture sets given in LR2P_Start, 3 or 4
    wchar_t mouseReader[520];
};

struct LR2Frame            // one rendered picture; written by C#, read in OnRenderEvent
{
    int32_t slot;
    int32_t flags;         // 1 mouse may turn it, 2 first picture after a cut (its motion means nothing)
    int64_t id;
    double simTime;        // seconds of the performance counter when the input of this picture was read
    double dt;             // seconds since the picture before it
    double mouseX, mouseY; // mouse counts that are already in it
    float camToWorld[9];   // rotation, rows
    float tanX, tanY;      // half field of view
    float degX, degY;      // degrees of turn per mouse count (right and down positive)
    float pitch, pitchMin, pitchMax;
    float extraYaw, extraPitch; // degrees per rendered picture that did not come from the mouse (stick, followed camera)
    float lens[4];         // HDRP lens distortion: theta, sigma, 1 / scale, sign (0 = none)
    float paperWhite;
    float gunShare;        // share of the own gun's motion that is carried on
    float sway[3];         // degrees per rendered picture around the camera's own axes (right, up, ahead): steps, breathing, a followed camera
    float reserved;
};
static_assert(sizeof(LR2Frame) == 160, "matches LR2PresentNative.Frame");

struct LR2Stats
{
    int32_t state;         // 0 off, 1 waiting for pictures, 2 showing, -1 failed
    int32_t error;         // HRESULT of the failure
    int64_t shown, rendered, late;
    double shownFps, renderedFps;
    double inputToDisplayMs;  // age of a rendered picture's input when it is first seen
    double mouseToDisplayMs;  // age of the mouse position the shown picture was turned to
    double gpuMs, marginMs, periodMs;
    int32_t composed;      // refreshes that the desktop composition adds (0 = straight to the display)
    int32_t mouseReader;   // 1 running
    double yaw, pitch, carry; // of the last picture
};
#pragma pack(pop)

// ---------------------------------------------------------------- helpers
static IUnityInterfaces* s_unity;
static IUnityGraphics* s_graphics;
static IUnityGraphicsD3D12v8* s_d3d12;
static IUnityLog* s_log;
static ID3D12Device* s_device;
static int s_eventBase = -1;
static HMODULE s_module;

static void Log(const char* format, ...)
{
    char text[640];
    va_list a;
    va_start(a, format);
    vsnprintf(text, sizeof text, format, a);
    va_end(a);
    if (s_log) s_log->Log(kUnityLogTypeLog, text, "LR2Present.cpp", 0);
}

static double Now()
{
    static const double s = [] { LARGE_INTEGER f; QueryPerformanceFrequency(&f); return 1.0 / (double)f.QuadPart; }();
    LARGE_INTEGER t;
    QueryPerformanceCounter(&t);
    return t.QuadPart * s;
}
static double QpcSeconds(LONGLONG t)
{
    static const double s = [] { LARGE_INTEGER f; QueryPerformanceFrequency(&f); return 1.0 / (double)f.QuadPart; }();
    return t * s;
}

static D3D12_RESOURCE_BARRIER Barrier(ID3D12Resource* r, D3D12_RESOURCE_STATES a, D3D12_RESOURCE_STATES b);

struct Mat3 { double m[3][3]; };
static Mat3 Mul(const Mat3& a, const Mat3& b)
{
    Mat3 r{};
    for (int i = 0; i < 3; i++) for (int j = 0; j < 3; j++) for (int k = 0; k < 3; k++) r.m[i][j] += a.m[i][k] * b.m[k][j];
    return r;
}
static Mat3 Transpose(const Mat3& a) { Mat3 r; for (int i = 0; i < 3; i++) for (int j = 0; j < 3; j++) r.m[i][j] = a.m[j][i]; return r; }
// Unity's axes: x right, y up, z ahead, left-handed; positive yaw turns right, positive pitch looks down
static Mat3 RotY(double a) { double c = cos(a), s = sin(a); return { { { c, 0, s }, { 0, 1, 0 }, { -s, 0, c } } }; }
static Mat3 RotX(double a) { double c = cos(a), s = sin(a); return { { { 1, 0, 0 }, { 0, c, -s }, { 0, s, c } } }; }
static Mat3 RotZ(double a) { double c = cos(a), s = sin(a); return { { { c, -s, 0 }, { s, c, 0 }, { 0, 0, 1 } } }; }

static const int kSlots = 4, kBuffers = 3, kLists = 4, kWork = 2, kMaxShots = 48;
static const double kDeg = 3.14159265358979323846 / 180.0;

struct WarpConstants
{
    float back[3][4];
    float outSize[2], invOut[2];
    float s, sGun;
    uint32_t flags;
    float paperWhite;
    float lens[4];
    float auxSize[2], pad[2];
};
static_assert(sizeof(WarpConstants) == 28 * 4, "matches cbuffer C in LR2PresentWarp.hlsl");

enum SlotState { kFree, kReserved, kSubmitted, kReady, kShown, kRetired };

struct Slot
{
    std::atomic<int> state{ kFree };
    LR2Frame frame{};
    ID3D12Resource* color = nullptr;  // these three belong to Unity
    ID3D12Resource* hud = nullptr;
    ID3D12Resource* aux = nullptr;
    ComPtr<ID3D12Resource> tiles[3];
    UINT64 unityFence = 0, lastUse = 0;
    uint64_t reservedAt = 0;
    bool tilesDone = false, tilesReadable = false;
    int count = 0;                    // pictures shown from it
    double firstSeen = 0;
};

struct Shot { ComPtr<ID3D12Resource> buffer; std::wstring file; };

// ---------------------------------------------------------------- NVIDIA Reflex (NVAPI, through the driver's own library)
// Structures and numbers as published in NVIDIA's nvapi.h and nvapi_interface.h (MIT licence).
namespace reflex
{
#pragma pack(push, 8)
    struct SleepMode { uint32_t version; uint8_t lowLatency, boost; uint32_t minimumIntervalUs; uint8_t useMarkers, useMinQueueTime, rsvd[30]; };
    struct SleepStatus { uint32_t version; uint8_t lowLatency, fsVrr, cplVsync; uint32_t sleepIntervalUs; uint8_t useGameSleep, iFlip, fgMultiplier, dfgControl; uint32_t dfgTargetUs; uint8_t rsvd[114]; };
    struct Marker { uint32_t version; uint64_t frameId; int32_t type; uint64_t rsvd0; uint8_t rsvd[56]; };
    struct Report
    {
        uint64_t frameId, inputSample, simStart, simEnd, submitStart, submitEnd, presentStart, presentEnd, driverStart, driverEnd, queueStart, queueEnd, gpuStart, gpuEnd;
        uint32_t gpuActiveUs, gpuFrameUs;
        uint64_t cameraConstructed;
        uint32_t crossAdapterUs, aiFrameUs;
        uint8_t rsvd[104];
    };
    struct Latency { uint32_t version; Report report[64]; uint8_t rsvd[32]; };
#pragma pack(pop)
    template <class T> static uint32_t Version(int v) { return (uint32_t)sizeof(T) | ((uint32_t)v << 16); }

    typedef void* (__cdecl* Query)(uint32_t);
    static int(__cdecl* s_setMode)(IUnknown*, SleepMode*);
    static int(__cdecl* s_status)(IUnknown*, SleepStatus*);
    static int(__cdecl* s_sleep)(IUnknown*);
    static int(__cdecl* s_marker)(IUnknown*, Marker*);
    static int(__cdecl* s_latency)(IUnknown*, Latency*);
    static int(__cdecl* s_outOfBand)(ID3D12CommandQueue*, int);
    static int s_ready;   // 0 not tried, 1 ready, -1 not there
    static int s_markerCode, s_sleepCode;   // last answers of the driver

    static bool Init()
    {
        if (s_ready) return s_ready > 0;
        s_ready = -1;
        HMODULE m = LoadLibraryExW(L"nvapi64.dll", nullptr, LOAD_LIBRARY_SEARCH_SYSTEM32);
        if (!m || !s_device) return false;
        auto q = (Query)(void*)GetProcAddress(m, "nvapi_QueryInterface");
        if (!q) return false;
        auto init = (int(__cdecl*)())q(0x0150e828);
        if (!init || init() != 0) return false;
        *(void**)&s_setMode = q(0xac1ca9e0);
        *(void**)&s_status = q(0xaef96ca1);
        *(void**)&s_sleep = q(0x852cd1d2);
        *(void**)&s_marker = q(0xd9984c05);
        *(void**)&s_latency = q(0x1a587f9c);
        *(void**)&s_outOfBand = q(0x03d6e8cb);
        if (s_setMode && s_sleep && s_marker) s_ready = 1;
        return s_ready > 0;
    }

    // 0 and 1: the game's own work for a frame starts and ends, 2 and 3: giving it to the card, 4 and 5: showing it, 11 and 12: showing a
    // picture that is no frame of the game
    static void Mark(int type, uint64_t frame)
    {
        if (s_ready <= 0) return;
        Marker m{};
        m.version = Version<Marker>(1);
        m.frameId = frame;
        m.type = type;
        s_markerCode = s_marker(s_device, &m);
    }
}

// ---------------------------------------------------------------- presenter
class Presenter
{
public:
    bool Start(const LR2Config& c, ID3D12Resource** textures);
    void Stop();
    int Reserve();
    void Submit(const LR2Frame& f);
    void SetWanted(bool on) { m_wanted = on; }
    void SetOptions(int factor, int warp, int debug) { m_factor = factor; m_warp = warp; m_debug = debug; }
    void GetStats(LR2Stats* s) { std::lock_guard<std::mutex> g(m_statsLock); *s = m_stats; }
    bool Mouse(double* x, double* y);
    void Check(int count, const wchar_t* folder);
    void Dump(int count, const wchar_t* folder);
    void TestMouse(double countsPerSecond);

private:
    bool Fail(const char* where, HRESULT hr);
    bool CreateQueues();
    bool CreatePipelines();
    bool CreateSwapChain();
    bool CreateTextures();
    bool StartMouseReader();
    ComPtr<ID3D12Resource> Texture(UINT w, UINT h, DXGI_FORMAT f, D3D12_RESOURCE_STATES state, const wchar_t* name);
    D3D12_CPU_DESCRIPTOR_HANDLE Cpu(int i) { auto h = m_heap->GetCPUDescriptorHandleForHeapStart(); h.ptr += (SIZE_T)i * m_step; return h; }
    D3D12_GPU_DESCRIPTOR_HANDLE Gpu(int i) { auto h = m_heap->GetGPUDescriptorHandleForHeapStart(); h.ptr += (UINT64)i * m_step; return h; }
    void Srv(int i, ID3D12Resource* r);
    void Uav(int i, ID3D12Resource* r);

    void Run();
    void UpdateSlots();
    void UpdateTiming();
    double NextRefresh(double now, double lead);
    void SleepUntil(double t);
    ID3D12GraphicsCommandList* Begin();
    UINT64 Execute();
    bool CopyToDisplay(int work, UINT buffer);
    void Tiles(ID3D12GraphicsCommandList* list, Slot& s);
    void Warp(ID3D12GraphicsCommandList* list, Slot& s, double carry, double yaw, double pitch, int uav, bool plain);
    void Turn(const LR2Frame& f, double carry, double countX, double countY, bool mouse, double* yaw, double* pitch);
    void Photo(ID3D12GraphicsCommandList* list, std::vector<Shot>& to, const std::wstring& name);
    void SaveShots(std::vector<Shot>& shots);
    void Show(bool on);

    LR2Config m_c{};
    std::atomic<int> m_factor{ 4 }, m_warp{ 1 }, m_debug{ 0 };
    std::atomic<bool> m_wanted{ false }, m_quit{ false }, m_failed{ false };
    std::thread m_thread;
    HWND m_window = nullptr;

    ComPtr<ID3D12CommandQueue> m_compute, m_present;
    ComPtr<ID3D12Fence> m_fence, m_presentFence;
    UINT64 m_fenceValue = 0, m_presentValue = 0;
    HANDLE m_fenceEvent = nullptr;
    ID3D12Fence* m_unityFence = nullptr;
    ComPtr<ID3D12CommandAllocator> m_allocator[kLists];
    UINT64 m_listFence[kLists]{};
    ComPtr<ID3D12GraphicsCommandList> m_list;
    int m_listIndex = 0;
    // Windows lets only the swap chain's own queue write into its pictures, so this queue copies the finished picture in
    ComPtr<ID3D12CommandAllocator> m_copyAllocator[kLists];
    UINT64 m_copyFence[kLists]{};
    ComPtr<ID3D12GraphicsCommandList> m_copyList;
    int m_copyIndex = 0, m_workIndex = 0;
    UINT64 m_workFence[kWork]{};

    ComPtr<ID3D12RootSignature> m_root;
    ComPtr<ID3D12PipelineState> m_warpPso, m_tilePso, m_neighbourPso;
    ComPtr<ID3D12DescriptorHeap> m_heap;
    UINT m_step = 0;

    ComPtr<IDXGISwapChain3> m_swap;
    ComPtr<ID3D12Resource> m_back[kBuffers];
    HANDLE m_waitable = nullptr;
    ComPtr<IDCompositionDevice> m_dcomp;
    ComPtr<IDCompositionTarget> m_target;
    ComPtr<IDCompositionVisual> m_visual;
    bool m_visible = false;

    Slot m_slots[kSlots];
    int m_slotCount = kSlots, m_current = -1;
    uint64_t m_reserveCounter = 0;
    UINT m_auxW = 0, m_auxH = 0, m_tilesX = 0, m_tilesY = 0;
    ComPtr<ID3D12Resource> m_temp[3], m_work[kWork], m_copy;   // m_work: finished pictures for the display, m_copy: for test pictures
    bool m_tempReadable = false;

    // timing
    HANDLE m_timer = nullptr;
    double m_period = 1.0 / 60, m_nominal = 1.0 / 60, m_lastSync = 0, m_margin = 0.003, m_latency = 0, m_dt = 1.0 / 60;
    struct Pending { UINT id; double target; };
    std::vector<Pending> m_pending;
    int m_lag = 0, m_lateCount = 0, m_judged = 0, m_minLate = 99;
    UINT m_lastStatId = 0;
    LONGLONG m_firstSync = 0; UINT m_firstRefresh = 0;
    ComPtr<ID3D12QueryHeap> m_queries;
    ComPtr<ID3D12Resource> m_queryResult;
    UINT64 m_tickRate = 1;

    // mouse reader
    HANDLE m_mapping = nullptr, m_job = nullptr, m_process = nullptr;
    LR2MouseShared* m_mouse = nullptr;
    std::mutex m_testLock;                    // a made-up mouse for test runs
    bool m_test = false;
    double m_testSpeed = 0, m_testBase = 0, m_testStart = 0;

    std::mutex m_statsLock, m_shotLock;
    LR2Stats m_stats{};
    double m_rateStart = 0; int64_t m_rateShown = 0, m_rateRendered = 0;

    bool TestPicture();
    int m_checkLeft = 0, m_dumpLeft = 0;
    std::wstring m_checkFolder, m_dumpFolder;
    std::vector<Shot> m_shots;
    int m_shotNumber = 0;
};

static Presenter* s_presenter;
static std::mutex s_presenterLock;

bool Presenter::Fail(const char* where, HRESULT hr)
{
    if (!m_failed.exchange(true)) Log("[LR2] Presenter: %s failed (0x%08X), the game shows its own pictures", where, (unsigned)hr);
    std::lock_guard<std::mutex> g(m_statsLock);
    m_stats.state = -1;
    m_stats.error = hr;
    return false;
}

static BOOL CALLBACK FindUnityWindow(HWND h, LPARAM p)
{
    wchar_t name[64] = {};
    GetClassNameW(h, name, 63);
    if (wcscmp(name, L"UnityWndClass") != 0) return TRUE;
    *(HWND*)p = h;
    return FALSE;
}

bool Presenter::Start(const LR2Config& c, ID3D12Resource** textures)
{
    m_c = c;
    m_slotCount = std::clamp(c.slots, 3, kSlots);
    m_factor = c.factor;
    m_warp = c.warp;
    m_debug = c.debug;
    EnumThreadWindows(GetCurrentThreadId(), FindUnityWindow, (LPARAM)&m_window);
    if (!m_window) return Fail("finding the game's window", E_FAIL);
    m_unityFence = s_d3d12->GetFrameFence();
    if (!m_unityFence) return Fail("Unity's frame fence", E_FAIL);
    for (int i = 0; i < m_slotCount; i++)
    {
        m_slots[i].color = textures[i * 3];
        m_slots[i].hud = textures[i * 3 + 1];
        m_slots[i].aux = textures[i * 3 + 2];
        if (!m_slots[i].color || !m_slots[i].hud || !m_slots[i].aux) return Fail("picture sets", E_INVALIDARG);
    }
    D3D12_RESOURCE_DESC aux = m_slots[0].aux->GetDesc();
    m_auxW = (UINT)aux.Width; m_auxH = aux.Height;
    m_tilesX = (m_auxW + 15) / 16; m_tilesY = (m_auxH + 15) / 16;
    if (!CreateQueues() || !CreatePipelines() || !CreateSwapChain() || !CreateTextures()) return false;
    if (c.mouse && !StartMouseReader()) Log("[LR2] Presenter: no mouse reader (%lu), the view is not turned late", GetLastError());
    m_timer = CreateWaitableTimerExW(nullptr, nullptr, CREATE_WAITABLE_TIMER_HIGH_RESOLUTION, TIMER_ALL_ACCESS);
    if (!m_timer) m_timer = CreateWaitableTimerExW(nullptr, nullptr, 0, TIMER_ALL_ACCESS);
    {
        std::lock_guard<std::mutex> g(m_statsLock);
        m_stats.state = 1;
    }
    m_thread = std::thread([this] { Run(); });
    return true;
}

bool Presenter::CreateQueues()
{
    D3D12_COMMAND_QUEUE_DESC q{};
    q.Type = D3D12_COMMAND_LIST_TYPE_COMPUTE;
    q.Priority = D3D12_COMMAND_QUEUE_PRIORITY_HIGH;
    HRESULT hr = s_device->CreateCommandQueue(&q, IID_PPV_ARGS(&m_compute));
    if (FAILED(hr)) return Fail("the compute queue", hr);
    m_compute->SetName(L"LR2 warp");
    q.Type = D3D12_COMMAND_LIST_TYPE_DIRECT;
    hr = s_device->CreateCommandQueue(&q, IID_PPV_ARGS(&m_present));
    if (FAILED(hr)) return Fail("the present queue", hr);
    m_present->SetName(L"LR2 present");
    if (reflex::Init() && reflex::s_outOfBand)   // Reflex paces the game by its frames; these pictures are not frames of the game
    {
        reflex::s_outOfBand(m_compute.Get(), 2);
        reflex::s_outOfBand(m_present.Get(), 1);
    }
    hr = s_device->CreateFence(0, D3D12_FENCE_FLAG_NONE, IID_PPV_ARGS(&m_fence));
    if (SUCCEEDED(hr)) hr = s_device->CreateFence(0, D3D12_FENCE_FLAG_NONE, IID_PPV_ARGS(&m_presentFence));
    if (FAILED(hr)) return Fail("the fences", hr);
    m_fenceEvent = CreateEventW(nullptr, FALSE, FALSE, nullptr);
    for (auto& a : m_allocator)
    {
        hr = s_device->CreateCommandAllocator(D3D12_COMMAND_LIST_TYPE_COMPUTE, IID_PPV_ARGS(&a));
        if (FAILED(hr)) return Fail("the command memory", hr);
    }
    hr = s_device->CreateCommandList(0, D3D12_COMMAND_LIST_TYPE_COMPUTE, m_allocator[0].Get(), nullptr, IID_PPV_ARGS(&m_list));
    if (FAILED(hr)) return Fail("the command list", hr);
    m_list->Close();
    for (auto& a : m_copyAllocator)
        if (SUCCEEDED(hr)) hr = s_device->CreateCommandAllocator(D3D12_COMMAND_LIST_TYPE_DIRECT, IID_PPV_ARGS(&a));
    if (SUCCEEDED(hr)) hr = s_device->CreateCommandList(0, D3D12_COMMAND_LIST_TYPE_DIRECT, m_copyAllocator[0].Get(), nullptr, IID_PPV_ARGS(&m_copyList));
    if (FAILED(hr)) return Fail("the copy list", hr);
    m_copyList->Close();
    m_compute->GetTimestampFrequency(&m_tickRate);
    return true;
}

bool Presenter::CreatePipelines()
{
    D3D12_DESCRIPTOR_RANGE srv{ D3D12_DESCRIPTOR_RANGE_TYPE_SRV, 6, 0, 0, 0 };
    D3D12_DESCRIPTOR_RANGE uav{ D3D12_DESCRIPTOR_RANGE_TYPE_UAV, 3, 0, 0, 0 };
    D3D12_ROOT_PARAMETER p[3]{};
    p[0].ParameterType = D3D12_ROOT_PARAMETER_TYPE_32BIT_CONSTANTS;
    p[0].Constants.Num32BitValues = 28;
    p[1].ParameterType = D3D12_ROOT_PARAMETER_TYPE_DESCRIPTOR_TABLE;
    p[1].DescriptorTable = { 1, &srv };
    p[2].ParameterType = D3D12_ROOT_PARAMETER_TYPE_DESCRIPTOR_TABLE;
    p[2].DescriptorTable = { 1, &uav };
    D3D12_STATIC_SAMPLER_DESC s[2]{};
    for (int i = 0; i < 2; i++)
    {
        s[i].Filter = i == 0 ? D3D12_FILTER_MIN_MAG_MIP_LINEAR : D3D12_FILTER_MIN_MAG_MIP_POINT;
        s[i].AddressU = s[i].AddressV = s[i].AddressW = D3D12_TEXTURE_ADDRESS_MODE_CLAMP;
        s[i].MaxLOD = D3D12_FLOAT32_MAX;
        s[i].ShaderRegister = i;
    }
    D3D12_ROOT_SIGNATURE_DESC d{ 3, p, 2, s, D3D12_ROOT_SIGNATURE_FLAG_NONE };
    ComPtr<ID3DBlob> blob, error;
    HRESULT hr = D3D12SerializeRootSignature(&d, D3D_ROOT_SIGNATURE_VERSION_1, &blob, &error);
    if (SUCCEEDED(hr)) hr = s_device->CreateRootSignature(0, blob->GetBufferPointer(), blob->GetBufferSize(), IID_PPV_ARGS(&m_root));
    if (FAILED(hr)) return Fail("the root signature", hr);
    D3D12_COMPUTE_PIPELINE_STATE_DESC pso{};
    pso.pRootSignature = m_root.Get();
    pso.CS = { g_Warp, sizeof g_Warp };
    hr = s_device->CreateComputePipelineState(&pso, IID_PPV_ARGS(&m_warpPso));
    pso.CS = { g_Tile, sizeof g_Tile };
    if (SUCCEEDED(hr)) hr = s_device->CreateComputePipelineState(&pso, IID_PPV_ARGS(&m_tilePso));
    pso.CS = { g_Neighbour, sizeof g_Neighbour };
    if (SUCCEEDED(hr)) hr = s_device->CreateComputePipelineState(&pso, IID_PPV_ARGS(&m_neighbourPso));
    if (FAILED(hr)) return Fail("the shaders", hr);
    return true;
}

bool Presenter::CreateSwapChain()
{
    ComPtr<IDXGIFactory4> factory;
    HRESULT hr = CreateDXGIFactory2(0, IID_PPV_ARGS(&factory));
    if (FAILED(hr)) return Fail("DXGI", hr);
    DXGI_SWAP_CHAIN_DESC1 d{};
    d.Width = m_c.width;
    d.Height = m_c.height;
    d.Format = DXGI_FORMAT_R10G10B10A2_UNORM;
    d.SampleDesc.Count = 1;
    d.BufferUsage = DXGI_USAGE_RENDER_TARGET_OUTPUT;   // Direct3D 12 refuses compute access here, so the finished picture is copied in
    d.BufferCount = kBuffers;
    d.Scaling = DXGI_SCALING_STRETCH;
    d.SwapEffect = DXGI_SWAP_EFFECT_FLIP_DISCARD;
    d.AlphaMode = DXGI_ALPHA_MODE_IGNORE;
    d.Flags = DXGI_SWAP_CHAIN_FLAG_FRAME_LATENCY_WAITABLE_OBJECT;
    ComPtr<IDXGISwapChain1> one;
    hr = factory->CreateSwapChainForComposition(m_present.Get(), &d, nullptr, &one);
    if (FAILED(hr)) return Fail("the swap chain", hr);
    hr = one.As(&m_swap);
    if (FAILED(hr)) return Fail("the swap chain (3)", hr);
    DXGI_COLOR_SPACE_TYPE space = m_c.hdr ? DXGI_COLOR_SPACE_RGB_FULL_G2084_NONE_P2020 : DXGI_COLOR_SPACE_RGB_FULL_G22_NONE_P709;
    hr = m_swap->SetColorSpace1(space);
    if (FAILED(hr)) return Fail("the colour space", hr);
    m_swap->SetMaximumFrameLatency(1);
    m_waitable = m_swap->GetFrameLatencyWaitableObject();
    for (UINT i = 0; i < kBuffers; i++)
    {
        hr = m_swap->GetBuffer(i, IID_PPV_ARGS(&m_back[i]));
        if (FAILED(hr)) return Fail("the swap chain's pictures", hr);
    }
    hr = DCompositionCreateDevice(nullptr, IID_PPV_ARGS(&m_dcomp));
    if (SUCCEEDED(hr)) hr = m_dcomp->CreateTargetForHwnd(m_window, TRUE, &m_target);
    if (SUCCEEDED(hr)) hr = m_dcomp->CreateVisual(&m_visual);
    if (SUCCEEDED(hr)) hr = m_visual->SetContent(m_swap.Get());
    if (FAILED(hr)) return Fail("placing it over the game's window", hr);

    // first guess of the refresh time; the swap chain's statistics correct it
    MONITORINFOEXW mi{};
    mi.cbSize = sizeof mi;
    DEVMODEW mode{};
    mode.dmSize = sizeof mode;
    if (GetMonitorInfoW(MonitorFromWindow(m_window, MONITOR_DEFAULTTONEAREST), &mi) && EnumDisplaySettingsW(mi.szDevice, ENUM_CURRENT_SETTINGS, &mode) && mode.dmDisplayFrequency > 1)
        m_period = 1.0 / mode.dmDisplayFrequency;
    m_nominal = m_period;
    m_lastSync = Now();
    return true;
}

ComPtr<ID3D12Resource> Presenter::Texture(UINT w, UINT h, DXGI_FORMAT f, D3D12_RESOURCE_STATES state, const wchar_t* name)
{
    D3D12_HEAP_PROPERTIES heap{ D3D12_HEAP_TYPE_DEFAULT };
    D3D12_RESOURCE_DESC d{};
    d.Dimension = D3D12_RESOURCE_DIMENSION_TEXTURE2D;
    d.Width = w;
    d.Height = h;
    d.DepthOrArraySize = 1;
    d.MipLevels = 1;
    d.Format = f;
    d.SampleDesc.Count = 1;
    d.Flags = D3D12_RESOURCE_FLAG_ALLOW_UNORDERED_ACCESS;
    ComPtr<ID3D12Resource> r;
    HRESULT hr = s_device->CreateCommittedResource(&heap, D3D12_HEAP_FLAG_NONE, &d, state, nullptr, IID_PPV_ARGS(&r));
    if (FAILED(hr)) Fail("a texture", hr);
    else r->SetName(name);
    return r;
}

static DXGI_FORMAT ReadFormat(DXGI_FORMAT f)
{
    switch (f)
    {
        case DXGI_FORMAT_R8G8B8A8_TYPELESS: return DXGI_FORMAT_R8G8B8A8_UNORM_SRGB;
        case DXGI_FORMAT_B8G8R8A8_TYPELESS: return DXGI_FORMAT_B8G8R8A8_UNORM_SRGB;
        case DXGI_FORMAT_R16G16B16A16_TYPELESS: return DXGI_FORMAT_R16G16B16A16_FLOAT;
        case DXGI_FORMAT_R10G10B10A2_TYPELESS: return DXGI_FORMAT_R10G10B10A2_UNORM;
        default: return f;
    }
}

void Presenter::Srv(int i, ID3D12Resource* r)
{
    D3D12_SHADER_RESOURCE_VIEW_DESC v{};
    D3D12_RESOURCE_DESC d = r->GetDesc();
    v.Format = ReadFormat(d.Format);
    v.Shader4ComponentMapping = D3D12_DEFAULT_SHADER_4_COMPONENT_MAPPING;
    v.ViewDimension = D3D12_SRV_DIMENSION_TEXTURE2D;
    v.Texture2D.MipLevels = 1;
    s_device->CreateShaderResourceView(r, &v, Cpu(i));
}

void Presenter::Uav(int i, ID3D12Resource* r)
{
    D3D12_UNORDERED_ACCESS_VIEW_DESC v{};
    v.Format = r->GetDesc().Format;
    v.ViewDimension = D3D12_UAV_DIMENSION_TEXTURE2D;
    s_device->CreateUnorderedAccessView(r, nullptr, &v, Cpu(i));
}

// descriptor heap: per set 6 read views (colour, HUD, motion, three tile maps), then 3 write views of its tile maps; then the read views
// for the two tile passes, the write views of the temporary maps, and one write view (with two spare ones) for m_work and for m_copy
static const int kSetViews = 9, kTileIn = kSlots * kSetViews, kTempIn = kTileIn + kSlots * 6, kTempOut = kTempIn + 6, kOut = kTempOut + 3, kViews = kOut + (kWork + 1) * 3;
static const int kToFile = kWork;   // targets of Warp: 0 to kWork - 1 = m_work, then m_copy

bool Presenter::CreateTextures()
{
    D3D12_DESCRIPTOR_HEAP_DESC h{ D3D12_DESCRIPTOR_HEAP_TYPE_CBV_SRV_UAV, (UINT)kViews, D3D12_DESCRIPTOR_HEAP_FLAG_SHADER_VISIBLE };
    HRESULT hr = s_device->CreateDescriptorHeap(&h, IID_PPV_ARGS(&m_heap));
    if (FAILED(hr)) return Fail("the descriptor heap", hr);
    m_step = s_device->GetDescriptorHandleIncrementSize(D3D12_DESCRIPTOR_HEAP_TYPE_CBV_SRV_UAV);
    for (auto& t : m_temp)
    {
        t = Texture(m_tilesX, m_tilesY, DXGI_FORMAT_R16G16B16A16_FLOAT, D3D12_RESOURCE_STATE_UNORDERED_ACCESS, L"LR2 tiles");
        if (!t) return false;
    }
    for (int i = 0; i < m_slotCount; i++)
    {
        auto& s = m_slots[i];
        for (auto& t : s.tiles)
        {
            t = Texture(m_tilesX, m_tilesY, DXGI_FORMAT_R16G16B16A16_FLOAT, D3D12_RESOURCE_STATE_UNORDERED_ACCESS, L"LR2 tiles of a set");
            if (!t) return false;
        }
        int v = i * kSetViews;
        Srv(v, s.color); Srv(v + 1, s.hud); Srv(v + 2, s.aux);
        for (int k = 0; k < 3; k++) { Srv(v + 3 + k, s.tiles[k].Get()); Uav(v + 6 + k, s.tiles[k].Get()); }
        for (int k = 0; k < 6; k++) Srv(kTileIn + i * 6 + k, s.aux);
    }
    for (int k = 0; k < 6; k++) Srv(kTempIn + k, m_temp[k % 3].Get());
    for (int k = 0; k < 3; k++) Uav(kTempOut + k, m_temp[k].Get());
    for (int i = 0; i < kWork; i++)
    {
        m_work[i] = Texture(m_c.width, m_c.height, DXGI_FORMAT_R10G10B10A2_UNORM, D3D12_RESOURCE_STATE_COPY_SOURCE, L"LR2 picture for the display");
        if (!m_work[i]) return false;
        for (int k = 0; k < 3; k++) Uav(kOut + i * 3 + k, m_work[i].Get());
    }

    D3D12_QUERY_HEAP_DESC q{ D3D12_QUERY_HEAP_TYPE_TIMESTAMP, kLists * 2, 0 };
    hr = s_device->CreateQueryHeap(&q, IID_PPV_ARGS(&m_queries));
    D3D12_HEAP_PROPERTIES heap{ D3D12_HEAP_TYPE_READBACK };
    D3D12_RESOURCE_DESC d{};
    d.Dimension = D3D12_RESOURCE_DIMENSION_BUFFER;
    d.Width = kLists * 2 * sizeof(UINT64);
    d.Height = d.DepthOrArraySize = d.MipLevels = 1;
    d.SampleDesc.Count = 1;
    d.Layout = D3D12_TEXTURE_LAYOUT_ROW_MAJOR;
    if (SUCCEEDED(hr)) hr = s_device->CreateCommittedResource(&heap, D3D12_HEAP_FLAG_NONE, &d, D3D12_RESOURCE_STATE_COPY_DEST, nullptr, IID_PPV_ARGS(&m_queryResult));
    if (FAILED(hr)) return Fail("the time measurement", hr);
    return true;
}

// ---------------------------------------------------------------- mouse
// Windows gives a process one raw mouse stream, and Unity has it. A small program of our own (LR2MouseReader.exe) reads the movement
// counts a second time and adds them up in shared memory. It sees movement only, no buttons and no keys, and ends with the game.
bool Presenter::StartMouseReader()
{
    wchar_t name[64];
    swprintf_s(name, L"Local\\LR2Mouse_%lu", GetCurrentProcessId());
    m_mapping = CreateFileMappingW(INVALID_HANDLE_VALUE, nullptr, PAGE_READWRITE, 0, sizeof(LR2MouseShared), name);
    if (!m_mapping) return false;
    m_mouse = (LR2MouseShared*)MapViewOfFile(m_mapping, FILE_MAP_ALL_ACCESS, 0, 0, sizeof(LR2MouseShared));
    if (!m_mouse) return false;
    memset((void*)m_mouse, 0, sizeof *m_mouse);
    std::wstring command = L"\"" + std::wstring(m_c.mouseReader) + L"\" " + std::to_wstring(GetCurrentProcessId());
    m_job = CreateJobObjectW(nullptr, nullptr);
    JOBOBJECT_EXTENDED_LIMIT_INFORMATION limit{};
    limit.BasicLimitInformation.LimitFlags = JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE;
    SetInformationJobObject(m_job, JobObjectExtendedLimitInformation, &limit, sizeof limit);
    STARTUPINFOW si{};
    si.cb = sizeof si;
    PROCESS_INFORMATION pi{};
    if (!CreateProcessW(m_c.mouseReader, command.data(), nullptr, nullptr, FALSE, CREATE_NO_WINDOW | CREATE_SUSPENDED | HIGH_PRIORITY_CLASS, nullptr, nullptr, &si, &pi)) return false;
    AssignProcessToJobObject(m_job, pi.hProcess);
    ResumeThread(pi.hThread);
    CloseHandle(pi.hThread);
    m_process = pi.hProcess;
    return true;
}

void Presenter::TestMouse(double countsPerSecond)
{
    std::lock_guard<std::mutex> g(m_testLock);
    double now = Now();
    if (m_test) m_testBase += (now - m_testStart) * m_testSpeed;   // a new speed goes on from where the mouse is
    m_test = true;
    m_testStart = now;
    m_testSpeed = countsPerSecond;
}

bool Presenter::Mouse(double* x, double* y)
{
    {
        std::lock_guard<std::mutex> g(m_testLock);
        if (m_test) { *x = m_testBase + (Now() - m_testStart) * m_testSpeed; *y = 0; return true; }
    }
    if (!m_mouse || !m_mouse->ready) return false;
    *x = (double)InterlockedCompareExchange64(&m_mouse->x, 0, 0);
    *y = (double)InterlockedCompareExchange64(&m_mouse->y, 0, 0);
    return true;
}

// ---------------------------------------------------------------- picture sets
int Presenter::Reserve()   // main thread, once per rendered frame
{
    m_reserveCounter++;
    if (m_failed) return -1;
    for (int i = 0; i < m_slotCount; i++)
        if (m_slots[i].state == kReserved && m_reserveCounter - m_slots[i].reservedAt > 12) m_slots[i].state = kFree;   // its camera never rendered
    for (int i = 0; i < m_slotCount; i++)
    {
        int expected = kFree;
        if (!m_slots[i].state.compare_exchange_strong(expected, kReserved)) continue;
        m_slots[i].reservedAt = m_reserveCounter;
        return i;
    }
    return -1;
}

void Presenter::Submit(const LR2Frame& f)   // render thread, after the last draw into the set
{
    if (f.slot < 0 || f.slot >= m_slotCount) return;
    Slot& s = m_slots[f.slot];
    if (s.state != kReserved) return;
    s_d3d12->RequestResourceState(s.color, D3D12_RESOURCE_STATE_NON_PIXEL_SHADER_RESOURCE);
    s_d3d12->RequestResourceState(s.hud, D3D12_RESOURCE_STATE_NON_PIXEL_SHADER_RESOURCE);
    s_d3d12->RequestResourceState(s.aux, D3D12_RESOURCE_STATE_NON_PIXEL_SHADER_RESOURCE);
    s.frame = f;
    s.unityFence = s_d3d12->GetNextFrameFenceValue();
    s.tilesDone = false;
    s.count = 0;
    s.state = kSubmitted;
}

void Presenter::UpdateSlots()
{
    UINT64 done = m_unityFence->GetCompletedValue();
    if (done == UINT64_MAX) { Fail("the graphics device", DXGI_ERROR_DEVICE_REMOVED); return; }
    int newest = -1;
    for (int i = 0; i < m_slotCount; i++)
    {
        Slot& s = m_slots[i];
        if (s.state == kSubmitted && done >= s.unityFence) s.state = kReady;
        if (s.state == kReady && (newest < 0 || s.frame.id > m_slots[newest].frame.id)) newest = i;
    }
    if (newest >= 0 && (m_current < 0 || m_slots[newest].frame.id > m_slots[m_current].frame.id))
    {
        int old = m_current;
        {
            std::lock_guard<std::mutex> g(m_statsLock);
            m_stats.rendered++;
        }
        if (old >= 0)
        {
            const LR2Frame& a = m_slots[old].frame;
            const LR2Frame& b = m_slots[newest].frame;
            bool check;
            { std::lock_guard<std::mutex> g(m_shotLock); check = m_checkLeft > 0 && b.id == a.id + 1 && !((a.flags | b.flags) & 2); if (check) m_checkLeft--; }
            if (check)
            {
                // the prediction for the moment of the new picture next to the new picture itself
                wchar_t n[64];
                double carry = (b.simTime - a.simTime) / std::max(a.dt, 1e-4), yaw, pitch;
                Turn(a, carry, b.mouseX, b.mouseY, (a.flags & 1) != 0, &yaw, &pitch);
                if (auto* list = TestPicture() ? Begin() : nullptr)
                {
                    Warp(list, m_slots[old], carry, yaw, pitch, kToFile, false);
                    swprintf_s(n, L"check_%02d_predicted.bmp", m_shotNumber);
                    Photo(list, m_shots, m_checkFolder + n);
                    Warp(list, m_slots[old], 0, 0, 0, kToFile, true);          // what the display would show without the prediction
                    swprintf_s(n, L"check_%02d_held.bmp", m_shotNumber);
                    Photo(list, m_shots, m_checkFolder + n);
                    Warp(list, m_slots[newest], 0, 0, 0, kToFile, true);
                    swprintf_s(n, L"check_%02d_rendered.bmp", m_shotNumber++);
                    Photo(list, m_shots, m_checkFolder + n);
                    m_slots[old].lastUse = m_slots[newest].lastUse = Execute();
                    Log("[LR2] Presenter check: carry %.3f, yaw %.3f, pitch %.3f, dt %.2f ms", carry, yaw, pitch, a.dt * 1000);
                }
            }
            m_slots[old].state = kRetired;
        }
        for (int i = 0; i < m_slotCount; i++)
            if (i != newest && m_slots[i].state == kReady) m_slots[i].state = kRetired;
        m_slots[newest].state = kShown;
        m_current = newest;
    }
    UINT64 mine = m_fence->GetCompletedValue();
    for (auto& s : m_slots)
        if (s.state == kRetired && mine >= s.lastUse) s.state = kFree;
}

// ---------------------------------------------------------------- drawing
ID3D12GraphicsCommandList* Presenter::Begin()
{
    m_listIndex = (m_listIndex + 1) % kLists;
    if (m_fence->GetCompletedValue() < m_listFence[m_listIndex])
    {
        m_fence->SetEventOnCompletion(m_listFence[m_listIndex], m_fenceEvent);
        if (WaitForSingleObject(m_fenceEvent, 500) != WAIT_OBJECT_0) { Fail("waiting for the graphics card", DXGI_ERROR_DEVICE_HUNG); return nullptr; }
    }
    if (m_listFence[m_listIndex] > 0)
    {
        UINT64* t = nullptr;
        D3D12_RANGE range{ (SIZE_T)m_listIndex * 16, (SIZE_T)m_listIndex * 16 + 16 };
        if (SUCCEEDED(m_queryResult->Map(0, &range, (void**)&t)))
        {
            double ms = (double)(t[m_listIndex * 2 + 1] - t[m_listIndex * 2]) * 1000.0 / (double)m_tickRate;
            D3D12_RANGE none{};
            m_queryResult->Unmap(0, &none);
            std::lock_guard<std::mutex> g(m_statsLock);
            if (ms > 0 && ms < 100) m_stats.gpuMs += (ms - m_stats.gpuMs) * 0.1;
        }
    }
    m_allocator[m_listIndex]->Reset();
    m_list->Reset(m_allocator[m_listIndex].Get(), nullptr);
    ID3D12DescriptorHeap* heaps[] = { m_heap.Get() };
    m_list->SetDescriptorHeaps(1, heaps);
    m_list->SetComputeRootSignature(m_root.Get());
    m_list->EndQuery(m_queries.Get(), D3D12_QUERY_TYPE_TIMESTAMP, m_listIndex * 2);
    return m_list.Get();
}

UINT64 Presenter::Execute()
{
    m_list->EndQuery(m_queries.Get(), D3D12_QUERY_TYPE_TIMESTAMP, m_listIndex * 2 + 1);
    m_list->ResolveQueryData(m_queries.Get(), D3D12_QUERY_TYPE_TIMESTAMP, m_listIndex * 2, 2, m_queryResult.Get(), m_listIndex * 16);
    HRESULT hr = m_list->Close();
    if (FAILED(hr)) { Fail("the command list", hr); return m_fenceValue; }
    ID3D12CommandList* lists[] = { m_list.Get() };
    m_compute->ExecuteCommandLists(1, lists);
    m_compute->Signal(m_fence.Get(), ++m_fenceValue);
    m_listFence[m_listIndex] = m_fenceValue;
    return m_fenceValue;
}

bool Presenter::CopyToDisplay(int work, UINT buffer)
{
    m_copyIndex = (m_copyIndex + 1) % kLists;
    if (m_presentFence->GetCompletedValue() < m_copyFence[m_copyIndex])
    {
        m_presentFence->SetEventOnCompletion(m_copyFence[m_copyIndex], m_fenceEvent);
        if (WaitForSingleObject(m_fenceEvent, 500) != WAIT_OBJECT_0) return Fail("waiting for the display's queue", DXGI_ERROR_DEVICE_HUNG);
    }
    m_copyAllocator[m_copyIndex]->Reset();
    m_copyList->Reset(m_copyAllocator[m_copyIndex].Get(), nullptr);
    auto b = Barrier(m_back[buffer].Get(), D3D12_RESOURCE_STATE_PRESENT, D3D12_RESOURCE_STATE_COPY_DEST);
    m_copyList->ResourceBarrier(1, &b);
    m_copyList->CopyResource(m_back[buffer].Get(), m_work[work].Get());
    b = Barrier(m_back[buffer].Get(), D3D12_RESOURCE_STATE_COPY_DEST, D3D12_RESOURCE_STATE_PRESENT);
    m_copyList->ResourceBarrier(1, &b);
    HRESULT hr = m_copyList->Close();
    if (FAILED(hr)) return Fail("the copy list", hr);
    ID3D12CommandList* lists[] = { m_copyList.Get() };
    m_present->Wait(m_fence.Get(), m_fenceValue);
    m_present->ExecuteCommandLists(1, lists);
    m_present->Signal(m_presentFence.Get(), ++m_presentValue);
    m_copyFence[m_copyIndex] = m_workFence[work] = m_presentValue;
    return true;
}

static D3D12_RESOURCE_BARRIER Barrier(ID3D12Resource* r, D3D12_RESOURCE_STATES a, D3D12_RESOURCE_STATES b)
{
    D3D12_RESOURCE_BARRIER x{};
    x.Type = D3D12_RESOURCE_BARRIER_TYPE_TRANSITION;
    x.Transition = { r, D3D12_RESOURCE_BARRIER_ALL_SUBRESOURCES, a, b };
    return x;
}

void Presenter::Tiles(ID3D12GraphicsCommandList* list, Slot& s)
{
    if (s.tilesDone) return;
    const auto read = D3D12_RESOURCE_STATE_NON_PIXEL_SHADER_RESOURCE, write = D3D12_RESOURCE_STATE_UNORDERED_ACCESS;
    D3D12_RESOURCE_BARRIER b[6];
    int n = 0, set = (int)(&s - m_slots);
    if (m_tempReadable) for (auto& t : m_temp) b[n++] = Barrier(t.Get(), read, write);
    if (s.tilesReadable) for (auto& t : s.tiles) b[n++] = Barrier(t.Get(), read, write);
    if (n) list->ResourceBarrier(n, b);
    struct { uint32_t auxW, auxH, tilesX, tilesY; float aspect; } c{ m_auxW, m_auxH, m_tilesX, m_tilesY, (float)m_c.width / (float)m_c.height };
    list->SetComputeRoot32BitConstants(0, 5, &c, 0);
    list->SetPipelineState(m_tilePso.Get());
    list->SetComputeRootDescriptorTable(1, Gpu(kTileIn + set * 6));
    list->SetComputeRootDescriptorTable(2, Gpu(kTempOut));
    list->Dispatch((m_tilesX + 7) / 8, (m_tilesY + 7) / 8, 1);
    for (int i = 0; i < 3; i++) b[i] = Barrier(m_temp[i].Get(), write, read);
    list->ResourceBarrier(3, b);
    list->SetPipelineState(m_neighbourPso.Get());
    list->SetComputeRootDescriptorTable(1, Gpu(kTempIn));
    list->SetComputeRootDescriptorTable(2, Gpu(set * kSetViews + 6));
    list->Dispatch((m_tilesX + 7) / 8, (m_tilesY + 7) / 8, 1);
    for (int i = 0; i < 3; i++) b[i] = Barrier(s.tiles[i].Get(), write, read);
    list->ResourceBarrier(3, b);
    m_tempReadable = s.tilesReadable = s.tilesDone = true;
}

// Degrees the view has turned since the picture was rendered.
void Presenter::Turn(const LR2Frame& f, double carry, double countX, double countY, bool mouse, double* yaw, double* pitch)
{
    double y = f.extraYaw * carry, p = f.extraPitch * carry;
    if (mouse)
    {
        y += (countX - f.mouseX) * f.degX;
        p += (countY - f.mouseY) * f.degY;
        p = std::clamp((double)f.pitch + p, (double)f.pitchMin, (double)f.pitchMax) - f.pitch;
    }
    // past 9 degrees the picture has too little at its edge to fill in: the turn is taken over more and more gently, up to 15
    auto soft = [](double v) { double a = fabs(v); return a <= 9 ? v : (v < 0 ? -1 : 1) * (9 + 6 * (1 - exp(-(a - 9) / 6))); };
    *yaw = soft(y);
    *pitch = soft(p);
}

void Presenter::Warp(ID3D12GraphicsCommandList* list, Slot& s, double carry, double yaw, double pitch, int target, bool plain)
{
    Tiles(list, s);
    const LR2Frame& f = s.frame;
    Mat3 cam;
    for (int i = 0; i < 9; i++) cam.m[i / 3][i % 3] = f.camToWorld[i];
    double w[3];
    for (int i = 0; i < 3; i++) w[i] = plain ? 0 : std::clamp(f.sway[i] * carry, -9.0, 9.0) * kDeg;
    Mat3 now = Mul(Mul(Mul(RotY(yaw * kDeg), cam), RotX(pitch * kDeg)), Mul(Mul(RotY(w[1]), RotX(w[0])), RotZ(w[2])));
    double tx = f.tanX, ty = f.tanY;
    Mat3 toRay{ { { 2 * tx, 0, -tx }, { 0, 2 * ty, -ty }, { 0, 0, 1 } } };   // uv 0,0 = bottom left, as in Unity
    Mat3 toUv{ { { 0.5 / tx, 0, 0.5 }, { 0, 0.5 / ty, 0.5 }, { 0, 0, 1 } } };
    Mat3 back = Mul(toUv, Mul(Transpose(cam), Mul(now, toRay)));

    WarpConstants c{};
    for (int i = 0; i < 3; i++) for (int j = 0; j < 3; j++) c.back[i][j] = (float)back.m[i][j];
    if (yaw == 0 && pitch == 0 && w[0] == 0 && w[1] == 0 && w[2] == 0) { memset(c.back, 0, sizeof c.back); c.back[0][0] = c.back[1][1] = c.back[2][2] = 1; }   // exact, so nothing is resampled
    c.outSize[0] = (float)m_c.width; c.outSize[1] = (float)m_c.height;
    c.invOut[0] = 1.0f / m_c.width; c.invOut[1] = 1.0f / m_c.height;
    c.s = (float)carry;
    c.sGun = (float)(carry * f.gunShare);
    const bool turned = c.back[0][1] != 0 || c.back[0][2] != 0 || c.back[1][0] != 0 || c.back[1][2] != 0 || c.back[2][0] != 0 || c.back[2][1] != 0;
    c.flags = (m_c.hdr ? 1u : 0u) | (m_debug && !plain ? 2u : 0u) | (f.lens[3] != 0 ? 4u : 0u) | (turned ? 8u : 0u);
    c.paperWhite = f.paperWhite;
    memcpy(c.lens, f.lens, sizeof c.lens);
    c.auxSize[0] = (float)m_auxW; c.auxSize[1] = (float)m_auxH;
    list->SetPipelineState(m_warpPso.Get());
    list->SetComputeRoot32BitConstants(0, 28, &c, 0);
    list->SetComputeRootDescriptorTable(1, Gpu((int)(&s - m_slots) * kSetViews));
    list->SetComputeRootDescriptorTable(2, Gpu(kOut + target * 3));
    list->Dispatch((m_c.width + 7) / 8, (m_c.height + 7) / 8, 1);
}

// ---------------------------------------------------------------- time
void Presenter::SleepUntil(double t)
{
    double left = t - Now();
    if (left > 0.0007)
    {
        LARGE_INTEGER due;
        due.QuadPart = -(LONGLONG)((left - 0.0005) * 1e7);
        SetWaitableTimer(m_timer, &due, 0, nullptr, nullptr, FALSE);
        WaitForSingleObject(m_timer, 100);
    }
    while (Now() < t) YieldProcessor();
}

double Presenter::NextRefresh(double now, double lead)
{
    return m_lastSync + std::ceil((now + lead - m_lastSync) / m_period) * m_period;
}

// When did the display refresh, and when were our pictures really seen?
void Presenter::UpdateTiming()
{
    DXGI_FRAME_STATISTICS st{};
    bool known = SUCCEEDED(m_swap->GetFrameStatistics(&st)) && st.SyncQPCTime.QuadPart != 0;
    double sync = known ? QpcSeconds(st.SyncQPCTime.QuadPart) : 0;
    if (!known || Now() - sync > 0.1)
    {
        // before the first pictures are out, the desktop's clock has to do
        DWM_TIMING_INFO d{};
        d.cbSize = sizeof d;
        if (SUCCEEDED(DwmGetCompositionTimingInfo(nullptr, &d)) && d.qpcRefreshPeriod > 0 && fabs(QpcSeconds(d.qpcRefreshPeriod) / m_period - 1) < 0.1)
            m_lastSync = QpcSeconds(d.qpcVBlank);
        return;
    }
    if (m_firstSync == 0 || st.SyncRefreshCount < m_firstRefresh) { m_firstSync = st.SyncQPCTime.QuadPart; m_firstRefresh = st.SyncRefreshCount; }
    UINT n = st.SyncRefreshCount - m_firstRefresh;
    if (n > 60)
    {
        double p = QpcSeconds(st.SyncQPCTime.QuadPart - m_firstSync) / n;
        // B386: measured against the display's own mode, never against the last measurement. A display that follows the game (G-Sync)
        // refreshes when a picture comes; the old check let the period creep from 6 to 22 ms over a session, and Reflex, which
        // allows one rendered picture per refresh, then held the game at 44 pictures a second.
        if (p > m_nominal * 0.94 && p < m_nominal * 1.06) m_period = p;
        if (n > 2000) { m_firstSync = st.SyncQPCTime.QuadPart; m_firstRefresh = st.SyncRefreshCount; }
    }
    m_lastSync = sync;
    if (st.PresentCount == m_lastStatId) return;
    m_lastStatId = st.PresentCount;
    double seen = sync - (double)(st.SyncRefreshCount - st.PresentRefreshCount) * m_period;
    for (size_t i = 0; i < m_pending.size(); i++)
    {
        if (m_pending[i].id != st.PresentCount) continue;
        int late = (int)std::lround((seen - m_pending[i].target) / m_period);
        m_pending.erase(m_pending.begin(), m_pending.begin() + i + 1);
        m_judged++;
        m_minLate = std::min(m_minLate, late);
        if (late > m_lag) { m_lateCount++; std::lock_guard<std::mutex> g(m_statsLock); m_stats.late++; }
        break;
    }
    if (m_judged >= 48)
    {
        if (m_minLate != m_lag && m_minLate >= 0 && m_minLate <= 3) m_lag = m_minLate;   // every picture is that late: the desktop composes
        else if (m_lateCount >= 3) m_margin = std::min(m_margin + 0.0004, m_period * 0.85);
        else if (m_lateCount == 0) m_margin = std::max(m_margin - 0.00005, 0.0015);
        m_judged = m_lateCount = 0;
        m_minLate = 99;
    }
}

void Presenter::Show(bool on)
{
    if (on == m_visible) return;
    m_visible = on;
    m_target->SetRoot(on ? m_visual.Get() : nullptr);
    m_dcomp->Commit();
    std::lock_guard<std::mutex> g(m_statsLock);
    m_stats.state = on ? 2 : 1;
}

void Presenter::Run()
{
    SetThreadDescription(GetCurrentThread(), L"LR2 presenter");
    SetThreadPriority(GetCurrentThread(), THREAD_PRIORITY_TIME_CRITICAL);
    bool token = false;   // the swap chain takes another picture
    while (!m_quit && !m_failed)
    {
        if (!token)
        {
            if (WaitForSingleObject(m_waitable, 100) == WAIT_OBJECT_0) token = true;
            UpdateTiming();
            if (!token) { UpdateSlots(); continue; }
        }
        UpdateSlots();
        if (!m_wanted || m_current < 0 || m_failed)
        {
            Show(false);
            if (!m_wanted && m_current >= 0) { m_slots[m_current].state = kRetired; m_current = -1; m_latency = 0; }
            Sleep(2);
            continue;
        }

        double refresh = NextRefresh(Now(), std::min(m_margin, 0.0012));
        SleepUntil(refresh - m_margin);
        UpdateSlots();
        if (m_current < 0 || m_failed) continue;
        Slot& s = m_slots[m_current];
        const LR2Frame& f = s.frame;
        bool fresh = s.count == 0;
        double seen = refresh + m_lag * m_period;
        double age = seen - f.simTime;
        if (fresh)
        {
            m_dt += (std::clamp(f.dt, 0.002, 0.2) - m_dt) * 0.1;
            // the delay follows slowly, so the shown time runs evenly while the rendered pictures come unevenly
            if (m_latency <= 0 || fabs(age - m_latency) > 0.15) m_latency = age;
            else m_latency += (age - m_latency) * 0.06;
        }
        int factor = std::clamp(m_factor.load(), 1, 4);
        double sim = seen - m_latency;
        if (!fresh)
        {
            // picture k of a rendered one belongs k parts of a frame after it; a late next frame is bridged at every refresh
            double since = seen - s.firstSeen;
            bool due = s.count < factor && since > s.count * m_dt / factor - m_period * 0.5;
            bool bridge = factor > 1 && since > m_dt * 1.15;
            if (!due && !bridge)
            {
                SleepUntil(refresh + 0.0002);
                UpdateTiming();
                continue;
            }
        }

        double carry = factor > 1 && !(f.flags & 2) ? std::clamp((sim - f.simTime) / std::max(f.dt, 1e-3), -0.5, 1.3) : 0;
        double x = 0, y = 0, yaw, pitch, read = Now();
        bool mouse = m_warp && (f.flags & 1) && Mouse(&x, &y);
        Turn(f, carry, x, y, mouse, &yaw, &pitch);
        auto* list = Begin();
        if (!list) break;
        UINT b = m_swap->GetCurrentBackBufferIndex();
        const int work = m_workIndex = (m_workIndex + 1) % kWork;
        if (m_workFence[work]) m_compute->Wait(m_presentFence.Get(), m_workFence[work]);   // the copy of the picture that was in it
        auto toWrite = Barrier(m_work[work].Get(), D3D12_RESOURCE_STATE_COPY_SOURCE, D3D12_RESOURCE_STATE_UNORDERED_ACCESS);
        auto toCopy = Barrier(m_work[work].Get(), D3D12_RESOURCE_STATE_UNORDERED_ACCESS, D3D12_RESOURCE_STATE_COPY_SOURCE);
        list->ResourceBarrier(1, &toWrite);
        Warp(list, s, carry, yaw, pitch, work, false);
        list->ResourceBarrier(1, &toCopy);
        bool dump;
        { std::lock_guard<std::mutex> g(m_shotLock); dump = m_dumpLeft > 0; if (dump) m_dumpLeft--; }
        if (dump && TestPicture())
        {
            Warp(list, s, carry, yaw, pitch, kToFile, false);
            wchar_t n[96];
            swprintf_s(n, L"shown_%02d_frame%lld_carry%03d.bmp", m_shotNumber++, (long long)f.id, (int)lround(carry * 100));
            Photo(list, m_shots, m_dumpFolder + n);
        }
        s.lastUse = Execute();
        if (fresh) s.firstSeen = seen;
        s.count++;
        if (!CopyToDisplay(work, b)) break;
        reflex::Mark(11, (uint64_t)f.id);
        HRESULT hr = m_swap->Present(1, 0);
        reflex::Mark(12, (uint64_t)f.id);
        token = false;
        if (FAILED(hr)) { Fail("showing a picture", hr); break; }
        UINT id = 0;
        if (SUCCEEDED(m_swap->GetLastPresentCount(&id))) m_pending.push_back({ id, refresh });
        if (m_pending.size() > 32) m_pending.erase(m_pending.begin());
        Show(true);

        {
            std::lock_guard<std::mutex> g(m_statsLock);
            m_stats.shown++;
            m_stats.marginMs = m_margin * 1000;
            m_stats.periodMs = m_period * 1000;
            m_stats.composed = m_lag;
            m_stats.mouseReader = m_mouse && m_mouse->ready ? 1 : 0;
            m_stats.yaw = yaw; m_stats.pitch = pitch; m_stats.carry = carry;
            if (fresh) m_stats.inputToDisplayMs += (age * 1000 - m_stats.inputToDisplayMs) * 0.05;
            if (mouse) m_stats.mouseToDisplayMs += ((seen - read) * 1000 - m_stats.mouseToDisplayMs) * 0.05;
            double t = Now();
            if (t - m_rateStart > 0.5)
            {
                m_stats.shownFps = (double)(m_stats.shown - m_rateShown) / (t - m_rateStart);
                m_stats.renderedFps = (double)(m_stats.rendered - m_rateRendered) / (t - m_rateStart);
                m_rateStart = t; m_rateShown = m_stats.shown; m_rateRendered = m_stats.rendered;
            }
        }
        bool save;
        { std::lock_guard<std::mutex> g(m_shotLock); save = !m_shots.empty() && m_checkLeft == 0 && m_dumpLeft == 0; }
        if (save) SaveShots(m_shots);
    }
    Show(false);
    // nothing may still be in work when the game's textures go away
    if (m_fence->GetCompletedValue() < m_fenceValue)
    {
        m_fence->SetEventOnCompletion(m_fenceValue, m_fenceEvent);
        WaitForSingleObject(m_fenceEvent, 1000);
    }
    m_present->Signal(m_presentFence.Get(), ++m_presentValue);
    if (m_presentFence->GetCompletedValue() < m_presentValue)
    {
        m_presentFence->SetEventOnCompletion(m_presentValue, m_fenceEvent);
        WaitForSingleObject(m_fenceEvent, 1000);
    }
}

// ---------------------------------------------------------------- test pictures
void Presenter::Check(int count, const wchar_t* folder)
{
    std::lock_guard<std::mutex> g(m_shotLock);
    m_checkFolder = std::wstring(folder) + L"\\";
    m_checkLeft = std::clamp(count, 0, kMaxShots / 2);
}
void Presenter::Dump(int count, const wchar_t* folder)
{
    std::lock_guard<std::mutex> g(m_shotLock);
    m_dumpFolder = std::wstring(folder) + L"\\";
    m_dumpLeft = std::clamp(count, 0, kMaxShots);
}

bool Presenter::TestPicture()
{
    if (m_copy) return true;
    m_copy = Texture(m_c.width, m_c.height, DXGI_FORMAT_R10G10B10A2_UNORM, D3D12_RESOURCE_STATE_UNORDERED_ACCESS, L"LR2 test picture");
    if (!m_copy) return false;
    for (int k = 0; k < 3; k++) Uav(kOut + kToFile * 3 + k, m_copy.Get());
    return true;
}

void Presenter::Photo(ID3D12GraphicsCommandList* list, std::vector<Shot>& to, const std::wstring& name)
{
    UINT pitch = (m_c.width * 4 + 255) & ~255u;
    D3D12_HEAP_PROPERTIES heap{ D3D12_HEAP_TYPE_READBACK };
    D3D12_RESOURCE_DESC d{};
    d.Dimension = D3D12_RESOURCE_DIMENSION_BUFFER;
    d.Width = (UINT64)pitch * m_c.height;
    d.Height = d.DepthOrArraySize = d.MipLevels = 1;
    d.SampleDesc.Count = 1;
    d.Layout = D3D12_TEXTURE_LAYOUT_ROW_MAJOR;
    Shot shot;
    shot.file = name;
    if (FAILED(s_device->CreateCommittedResource(&heap, D3D12_HEAP_FLAG_NONE, &d, D3D12_RESOURCE_STATE_COPY_DEST, nullptr, IID_PPV_ARGS(&shot.buffer)))) return;
    auto b = Barrier(m_copy.Get(), D3D12_RESOURCE_STATE_UNORDERED_ACCESS, D3D12_RESOURCE_STATE_COPY_SOURCE);
    list->ResourceBarrier(1, &b);
    D3D12_TEXTURE_COPY_LOCATION from{}, into{};
    from.pResource = m_copy.Get();
    from.Type = D3D12_TEXTURE_COPY_TYPE_SUBRESOURCE_INDEX;
    into.pResource = shot.buffer.Get();
    into.Type = D3D12_TEXTURE_COPY_TYPE_PLACED_FOOTPRINT;
    into.PlacedFootprint.Footprint = { DXGI_FORMAT_R10G10B10A2_UNORM, (UINT)m_c.width, (UINT)m_c.height, 1, pitch };
    list->CopyTextureRegion(&into, 0, 0, 0, &from, nullptr);
    b = Barrier(m_copy.Get(), D3D12_RESOURCE_STATE_COPY_SOURCE, D3D12_RESOURCE_STATE_UNORDERED_ACCESS);
    list->ResourceBarrier(1, &b);
    to.push_back(std::move(shot));
}

void Presenter::SaveShots(std::vector<Shot>& shots)
{
    m_fence->SetEventOnCompletion(m_fenceValue, m_fenceEvent);
    WaitForSingleObject(m_fenceEvent, 2000);
    std::vector<Shot> mine;
    mine.swap(shots);
    UINT w = m_c.width, h = m_c.height, pitch = (w * 4 + 255) & ~255u, row = (w * 3 + 3) & ~3u;
    std::thread([mine = std::move(mine), w, h, pitch, row]
    {
        std::vector<uint8_t> out((size_t)row * h);
        for (auto& s : mine)
        {
            uint8_t* p = nullptr;
            if (FAILED(s.buffer->Map(0, nullptr, (void**)&p))) continue;
            for (UINT y = 0; y < h; y++)
            {
                auto* a = (const uint32_t*)(p + (size_t)pitch * y);
                uint8_t* o = &out[(size_t)row * (h - 1 - y)];
                for (UINT x = 0; x < w; x++, o += 3) { o[2] = (uint8_t)((a[x] & 1023) >> 2); o[1] = (uint8_t)((a[x] >> 12) & 255); o[0] = (uint8_t)((a[x] >> 22) & 255); }
            }
            s.buffer->Unmap(0, nullptr);
            BITMAPFILEHEADER fh{ 0x4D42, (DWORD)(54 + out.size()), 0, 0, 54 };
            BITMAPINFOHEADER ih{ 40, (LONG)w, (LONG)h, 1, 24, BI_RGB, (DWORD)out.size() };
            FILE* f = nullptr;
            if (_wfopen_s(&f, s.file.c_str(), L"wb") || !f) continue;
            fwrite(&fh, 14, 1, f);
            fwrite(&ih, 40, 1, f);
            fwrite(out.data(), 1, out.size(), f);
            fclose(f);
        }
        Log("[LR2] Presenter: %d test pictures saved", (int)mine.size());
    }).detach();
}

void Presenter::Stop()
{
    m_quit = true;
    if (m_thread.joinable()) m_thread.join();
    if (m_target) { m_target->SetRoot(nullptr); m_dcomp->Commit(); m_dcomp->WaitForCommitCompletion(); }
    if (m_process) CloseHandle(m_process);
    if (m_job) CloseHandle(m_job);   // ends the mouse reader
    if (m_mouse) UnmapViewOfFile((void*)m_mouse);
    if (m_mapping) CloseHandle(m_mapping);
    if (m_waitable) CloseHandle(m_waitable);
    if (m_timer) CloseHandle(m_timer);
    if (m_fenceEvent) CloseHandle(m_fenceEvent);
    m_process = m_job = m_mapping = m_waitable = m_timer = m_fenceEvent = nullptr;
    m_mouse = nullptr;
}

// ---------------------------------------------------------------- functions for C#
static uint64_t s_renderFrame;   // render thread only: the frame it works on
static void UNITY_INTERFACE_API OnRenderEvent(int id, void* data)
{
    int e = id - s_eventBase;
    if (e == 0 && data)
    {
        std::lock_guard<std::mutex> g(s_presenterLock);
        if (s_presenter) s_presenter->Submit(*(const LR2Frame*)data);
    }
    else if (e >= 1 && e <= 4 && reflex::s_ready > 0)   // 1 and 2: the game starts and ends giving work to the card, 3 and 4: showing the picture
    {
        if (e == 1) s_renderFrame = (uint64_t)(uintptr_t)data;
        reflex::Mark(e + 1, (uint64_t)(uintptr_t)data);
    }
}

// The same without data: the frame number is the one the last event 1 brought.
static void UNITY_INTERFACE_API OnPlainEvent(int id) { OnRenderEvent(id, (void*)(uintptr_t)s_renderFrame); }

static void UNITY_INTERFACE_API OnDeviceEvent(UnityGfxDeviceEventType type)
{
    if (type == kUnityGfxDeviceEventInitialize && s_graphics && s_graphics->GetRenderer() == kUnityGfxRendererD3D12)
    {
        s_d3d12 = s_unity->Get<IUnityGraphicsD3D12v8>();
        if (!s_d3d12) return;
        s_device = s_d3d12->GetDevice();
        if (s_eventBase < 0) s_eventBase = s_graphics->ReserveEventIDRange(8);
        UnityD3D12PluginEventConfig c{};
        c.graphicsQueueAccess = kUnityD3D12GraphicsQueueAccess_DontCare;
        c.flags = 0;
        c.ensureActiveRenderTextureIsBound = false;
        for (int i = 0; i < 8; i++) s_d3d12->ConfigureEvent(s_eventBase + i, &c);
    }
    else if (type == kUnityGfxDeviceEventShutdown)
    {
        std::lock_guard<std::mutex> g(s_presenterLock);
        if (s_presenter) { s_presenter->Stop(); delete s_presenter; s_presenter = nullptr; }
        s_device = nullptr;
        s_d3d12 = nullptr;
    }
}

extern "C" void UNITY_INTERFACE_EXPORT UNITY_INTERFACE_API UnityPluginLoad(IUnityInterfaces* u)
{
    s_unity = u;
    s_log = u->Get<IUnityLog>();
    s_graphics = u->Get<IUnityGraphics>();
    if (!s_graphics) return;
    s_graphics->RegisterDeviceEventCallback(OnDeviceEvent);
    OnDeviceEvent(kUnityGfxDeviceEventInitialize);
}

extern "C" void UNITY_INTERFACE_EXPORT UNITY_INTERFACE_API UnityPluginUnload()
{
    if (s_graphics) s_graphics->UnregisterDeviceEventCallback(OnDeviceEvent);
    OnDeviceEvent(kUnityGfxDeviceEventShutdown);
}

#define LR2P extern "C" __declspec(dllexport)

/// 1 when the plugin runs with Direct3D 12 (bit 0) and NVIDIA's Reflex is there (bit 1).
LR2P int LR2P_Capabilities() { return (s_device ? 1 : 0) | (reflex::Init() ? 2 : 0); }
LR2P UnityRenderingEventAndData LR2P_RenderEvent() { return OnRenderEvent; }
LR2P UnityRenderingEvent LR2P_PlainEvent() { return OnPlainEvent; }
LR2P int LR2P_EventBase() { return s_eventBase; }
LR2P double LR2P_Time() { return Now(); }

LR2P int LR2P_Start(const LR2Config* c, void** textures)
{
    if (!s_device || !c || !textures) return 0;
    std::lock_guard<std::mutex> g(s_presenterLock);
    if (s_presenter) { s_presenter->Stop(); delete s_presenter; s_presenter = nullptr; }
    auto* p = new Presenter();
    if (!p->Start(*c, (ID3D12Resource**)textures)) { p->Stop(); delete p; return 0; }
    s_presenter = p;
    return 1;
}
LR2P void LR2P_Stop()
{
    std::lock_guard<std::mutex> g(s_presenterLock);
    if (s_presenter) { s_presenter->Stop(); delete s_presenter; s_presenter = nullptr; }
}
LR2P int LR2P_Reserve() { return s_presenter ? s_presenter->Reserve() : -1; }
LR2P void LR2P_Show(int on) { if (s_presenter) s_presenter->SetWanted(on != 0); }
LR2P void LR2P_Options(int factor, int warp, int debug) { if (s_presenter) s_presenter->SetOptions(factor, warp, debug); }
LR2P int LR2P_Stats(LR2Stats* s) { if (!s_presenter) { memset(s, 0, sizeof *s); return 0; } s_presenter->GetStats(s); return 1; }
LR2P int LR2P_Mouse(double* x, double* y) { return s_presenter && s_presenter->Mouse(x, y) ? 1 : 0; }
LR2P void LR2P_Check(int count, const wchar_t* folder) { if (s_presenter) s_presenter->Check(count, folder); }
LR2P void LR2P_Dump(int count, const wchar_t* folder) { if (s_presenter) s_presenter->Dump(count, folder); }
/// Test: the mouse turns evenly by itself (counts per second), for the game and for the presenter alike.
LR2P void LR2P_TestMouse(double countsPerSecond) { if (s_presenter) s_presenter->TestMouse(countsPerSecond); }

LR2P int LR2P_ReflexMode(int lowLatency, int boost, int minimumIntervalUs)
{
    if (!reflex::Init()) return 0;
    reflex::SleepMode m{};
    m.version = reflex::Version<reflex::SleepMode>(1);
    m.lowLatency = lowLatency != 0;
    m.boost = boost != 0;
    m.minimumIntervalUs = (uint32_t)std::max(0, minimumIntervalUs);
    return reflex::s_setMode(s_device, &m) == 0 ? 1 : 0;
}
LR2P int LR2P_ReflexSleep() { return reflex::s_ready > 0 && (reflex::s_sleepCode = reflex::s_sleep(s_device)) == 0 ? 1 : 0; }
LR2P void LR2P_ReflexMarker(int type, uint64_t frame) { reflex::Mark(type, frame); }
/// Mean of the last reported frames: from the start of the simulation to the end of the card's work, and the card's work alone (ms).
LR2P int LR2P_ReflexLatency(double* simToGpuEndMs, double* gpuMs, int* sleepStatus)
{
    if (reflex::s_ready <= 0 || !reflex::s_latency) return 0;
    static reflex::Latency l;
    l.version = reflex::Version<reflex::Latency>(1);
    int code = reflex::s_latency(s_device, &l);
    wchar_t log[MAX_PATH];
    if (GetEnvironmentVariableW(L"LR2_REFLEX_LOG", log, MAX_PATH))   // what the driver says, for tests
    {
        FILE* f = nullptr;
        if (_wfopen_s(&f, log, L"a") == 0 && f)
        {
            reflex::SleepStatus s{};
            s.version = reflex::Version<reflex::SleepStatus>(1);
            int sc = reflex::s_status ? reflex::s_status(s_device, &s) : -1;
            fprintf(f, "latency %d, marker %d, sleep %d, status %d: low latency %d, interval %u us, sleep called %d, independent flip %d, vrr %d, size %u\n", code, reflex::s_markerCode, reflex::s_sleepCode, sc,
                s.lowLatency, s.sleepIntervalUs, s.useGameSleep, s.iFlip, s.fsVrr, (unsigned)sizeof(reflex::Latency));
            for (int i : { 0, 62, 63 })
            {
                auto& r = l.report[i];
                uint64_t z = r.simStart;
                auto d = [z](uint64_t v) { return v ? (long long)(v - z) : -1LL; };
                fprintf(f, "  %d: frame %llu, sim start %llu, sim end %lld, submit %lld..%lld, present %lld..%lld, driver %lld..%lld, queue %lld..%lld, card %lld..%lld, active %u, frame time %u\n", i, (unsigned long long)r.frameId,
                    (unsigned long long)r.simStart, d(r.simEnd), d(r.submitStart), d(r.submitEnd), d(r.presentStart), d(r.presentEnd), d(r.driverStart), d(r.driverEnd), d(r.queueStart), d(r.queueEnd), d(r.gpuStart), d(r.gpuEnd), r.gpuActiveUs, r.gpuFrameUs);
            }
            fclose(f);
        }
    }
    if (code != 0) return 0;
    double sum = 0, gpu = 0;
    int n = 0;
    for (auto& r : l.report)
        if (r.frameId && r.simStart && r.gpuEnd > r.simStart && r.gpuEnd - r.simStart < 500000) { sum += (double)(r.gpuEnd - r.simStart); gpu += r.gpuActiveUs; n++; }
    if (n == 0) return 0;
    *simToGpuEndMs = sum / n / 1000;
    *gpuMs = gpu / n / 1000;
    reflex::SleepStatus s{};
    s.version = reflex::Version<reflex::SleepStatus>(1);
    *sleepStatus = reflex::s_status && reflex::s_status(s_device, &s) == 0 ? (s.lowLatency | s.useGameSleep << 1 | s.iFlip << 2 | s.fsVrr << 3) : -1;
    return n;
}

/// Graphics memory of this program in MB: what Windows grants it, what it uses, and what had to go to system memory.
LR2P int LR2P_VideoMemory(double* budget, double* used, double* elsewhere)
{
    static ComPtr<IDXGIAdapter3> adapter;
    if (!s_device) return 0;
    if (!adapter)
    {
        ComPtr<IDXGIFactory4> f;
        if (FAILED(CreateDXGIFactory2(0, IID_PPV_ARGS(&f))) || FAILED(f->EnumAdapterByLuid(s_device->GetAdapterLuid(), IID_PPV_ARGS(&adapter)))) return 0;
    }
    DXGI_QUERY_VIDEO_MEMORY_INFO a{}, b{};
    if (FAILED(adapter->QueryVideoMemoryInfo(0, DXGI_MEMORY_SEGMENT_GROUP_LOCAL, &a))) return 0;
    adapter->QueryVideoMemoryInfo(0, DXGI_MEMORY_SEGMENT_GROUP_NON_LOCAL, &b);
    *budget = a.Budget / 1048576.0;
    *used = a.CurrentUsage / 1048576.0;
    *elsewhere = b.CurrentUsage / 1048576.0;
    return 1;
}

/// Brightness (nits) at which Windows shows normal white on the display of the game's window while HDR runs, or 0. Main thread.
LR2P double LR2P_SdrWhite()
{
    HWND window = nullptr;
    EnumThreadWindows(GetCurrentThreadId(), FindUnityWindow, (LPARAM)&window);
    MONITORINFOEXW screen{};
    screen.cbSize = sizeof screen;
    if (!window || !GetMonitorInfoW(MonitorFromWindow(window, MONITOR_DEFAULTTOPRIMARY), &screen)) return 0;
    UINT32 pathCount = 0, modeCount = 0;
    if (GetDisplayConfigBufferSizes(QDC_ONLY_ACTIVE_PATHS, &pathCount, &modeCount) != ERROR_SUCCESS) return 0;
    std::vector<DISPLAYCONFIG_PATH_INFO> paths(pathCount);
    std::vector<DISPLAYCONFIG_MODE_INFO> modes(modeCount);
    if (QueryDisplayConfig(QDC_ONLY_ACTIVE_PATHS, &pathCount, paths.data(), &modeCount, modes.data(), nullptr) != ERROR_SUCCESS) return 0;
    for (UINT32 i = 0; i < pathCount; i++)
    {
        DISPLAYCONFIG_SOURCE_DEVICE_NAME name{};
        name.header = { DISPLAYCONFIG_DEVICE_INFO_GET_SOURCE_NAME, sizeof name, paths[i].sourceInfo.adapterId, paths[i].sourceInfo.id };
        if (DisplayConfigGetDeviceInfo(&name.header) != ERROR_SUCCESS || wcscmp(name.viewGdiDeviceName, screen.szDevice) != 0) continue;
        DISPLAYCONFIG_SDR_WHITE_LEVEL white{};
        white.header = { DISPLAYCONFIG_DEVICE_INFO_GET_SDR_WHITE_LEVEL, sizeof white, paths[i].targetInfo.adapterId, paths[i].targetInfo.id };
        if (DisplayConfigGetDeviceInfo(&white.header) == ERROR_SUCCESS) return white.SDRWhiteLevel * 80.0 / 1000.0;
    }
    return 0;
}

/// Gives Unity the mouse movement that has arrived since its last look, so the frame starts with the newest input. Main thread.
LR2P int LR2P_PumpMouse()
{
    MSG m;
    int n = 0;
    while (n < 512 && PeekMessageW(&m, nullptr, WM_INPUT, WM_INPUT, PM_REMOVE)) { DispatchMessageW(&m); n++; }
    return n;
}

BOOL APIENTRY DllMain(HMODULE m, DWORD reason, LPVOID)
{
    if (reason == DLL_PROCESS_ATTACH) { s_module = m; DisableThreadLibraryCalls(m); }
    return TRUE;
}

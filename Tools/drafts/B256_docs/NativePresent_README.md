# Tools/NativePresent

## Overview

`Tools/NativePresent` is the native part of the own frame presenter of the game. It owns a Direct3D 12 swap chain on its own window surface on top of the game window. It shows generated frames by extrapolation along motion vectors, applies frame warp to the newest mouse position, and makes NVIDIA Reflex calls. `LR2MouseReader` is a small separate program that reads raw mouse movement counts only, keeps no history, sees no buttons or keys, and ends together with the game.

## Files

- `LR2MouseReader.cpp`: Separate program that reads raw mouse movement counts into shared memory and exits when the game exits.
- `LR2MouseShared.h`: Shared header defining `LR2MouseShared` for mouse movement counts, timestamp, event count, and ready flag.
- `LR2Present.cpp`: Native Unity plugin implementing the Direct3D 12 swap chain, frame generation, frame warp, and NVIDIA Reflex calls.
- `LR2PresentNeighbour.h`: Header included by `LR2Present.cpp` (exact contents are open).
- `LR2PresentTile.h`: Header included by `LR2Present.cpp` (exact contents are open).
- `LR2PresentTiles.hlsl`: HLSL shader file in `Tools/NativePresent` (exact contents are open).
- `LR2PresentWarp.h`: Header included by `LR2Present.cpp` (exact contents are open).
- `LR2PresentWarp.hlsl`: HLSL shader file in `Tools/NativePresent` (exact contents are open).
- `build.bat`: Build script for the native plugin and mouse reader.
- `out`: Build output entry in `Tools/NativePresent` (exact contents are open).

## Building

Run `build.bat` in `Tools/NativePresent`. It requires the Visual Studio C++ tools (Visual Studio 2022 or newer) and uses no third-party code. The build results go to `Assets/Plugins` and `Assets/StreamingAssets`.

## Exported Functions

- `UnityPluginLoad(IUnityInterfaces* u)`
- `UnityPluginUnload()`
- `LR2P_*` functions (`LR2P_Start` is referenced in `LR2Present.cpp`; the full list of `LR2P_` exports is open)
- `OnRenderEvent` (called on Unity render thread; export signature is open)

## Switching the Presenter Off

Open Settings, go to the DISPLAY tab, and turn frame generation and frame warp off.

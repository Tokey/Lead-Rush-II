# Tooling Flags and Environment Variables

Scripted runs keep HDR, frame generation, frame warp and Reflex off unless a flag asks for them.

## Picture output (HDR, frame generation, frame warp, Reflex)

| Name | Values | What it does | File |
| --- | --- | --- | --- |
| `LR2_REFLEX_LOG` | open (path up to `MAX_PATH`) | Writes what the driver says, for tests. | `Tools/NativePresent/LR2Present.cpp` |
| open (HDR, latency, native present CLI flags) | open | Extracts for `LR2HdrOutput.cs`, `LR2Latency.cs` and `LR2PresentNative.cs` are empty. | `Assets/LR2/Runtime/Core/LR2HdrOutput.cs`, `LR2Latency.cs`, `LR2PresentNative.cs` |

## Checks and dumps

| Name | Values | What it does | File |
| --- | --- | --- | --- |
| `-lr2PresentDrive` | open (scene string) | Starts presenter drive mode, skips check timer, listed in `AutomationFlags`. | `LR2FramePresenter.cs`, `LR2PresenterProbe.cs`, `LR2RunFlags.cs` |
| `-lr2DriveRealMouse` | flag | Disables the made-up mouse during presenter drive. | `Assets/LR2/Runtime/World/LR2PresenterProbe.cs` |
| `-lr2OutDir` | path string | Sets output folder when `LR2GraphicsCli.PresentFolder` is null. | `Assets/LR2/Runtime/World/LR2PresenterProbe.cs` |
| `-lr2DriveOutside` | flag | Calls `Outside` on home position and yaw. | `Assets/LR2/Runtime/World/LR2PresenterProbe.cs` |
| `-lr2DriveParts` | string | Filters which `Parts` run. | `Assets/LR2/Runtime/World/LR2PresenterProbe.cs` |
| `-lr2ScopeStudy` | string | Runs `ScopeStudy` and quits. | `Assets/LR2/Runtime/World/LR2PresenterProbe.cs` |
| `-lr2DriveStay` | flag | Waits 600 seconds instead of 1.5 seconds before quitting. | `Assets/LR2/Runtime/World/LR2PresenterProbe.cs` |
| `-lr2AimBench` | flag (open) | Scripted run flag in `AutomationFlags`. | `Assets/LR2/Runtime/Core/LR2RunFlags.cs` |
| `-lr2MenuMedia` | flag (open) | Scripted run flag in `AutomationFlags`. | `Assets/LR2/Runtime/Core/LR2RunFlags.cs` |
| `-lr2KillcamMedia` | flag (open) | Scripted run flag in `AutomationFlags`. | `Assets/LR2/Runtime/Core/LR2RunFlags.cs` |
| `-lr2FxMedia` | flag (open) | Scripted run flag in `AutomationFlags`. | `Assets/LR2/Runtime/Core/LR2RunFlags.cs` |
| `-lr2FxShots` | flag (open) | Scripted run flag in `AutomationFlags`. | `Assets/LR2/Runtime/Core/LR2RunFlags.cs` |
| `-lr2CaptureMedia` | flag (open) | Scripted run flag in `AutomationFlags`. | `Assets/LR2/Runtime/Core/LR2RunFlags.cs` |
| `-lr2CapturePreviews` | flag (open) | Scripted run flag in `AutomationFlags`. | `Assets/LR2/Runtime/Core/LR2RunFlags.cs` |
| `-lr2LightShots` | flag (open) | Scripted run flag in `AutomationFlags`. | `Assets/LR2/Runtime/Core/LR2RunFlags.cs` |
| `-lr2GifRun` | flag (open) | Scripted run flag in `AutomationFlags`. | `Assets/LR2/Runtime/Core/LR2RunFlags.cs` |
| `-lr2QaBot` | flag (open) | Scripted run flag in `AutomationFlags`. | `Assets/LR2/Runtime/Core/LR2RunFlags.cs` |
| `-lr2Robot` | flag (open) | Scripted run flag in `AutomationFlags`. | `Assets/LR2/Runtime/Core/LR2RunFlags.cs` |
| `-lr2PoseCheck` | flag (open) | Scripted run flag in `AutomationFlags`. | `Assets/LR2/Runtime/Core/LR2RunFlags.cs` |
| `-lr2ReplayCheck` | flag (open) | Scripted run flag in `AutomationFlags`. | `Assets/LR2/Runtime/Core/LR2RunFlags.cs` |
| `-lr2Verify` | flag (open) | Scripted run flag in `AutomationFlags`. | `Assets/LR2/Runtime/Core/LR2RunFlags.cs` |
| `-lr2DemoProbe` | flag (open) | Scripted run flag in `AutomationFlags`. | `Assets/LR2/Runtime/Core/LR2RunFlags.cs` |
| `-lr2DeathTest` | flag (open) | Scripted run flag in `AutomationFlags`. | `Assets/LR2/Runtime/Core/LR2RunFlags.cs` |
| `-lr2GripCheck` | flag (open) | Scripted run flag in `AutomationFlags`. | `Assets/LR2/Runtime/Core/LR2RunFlags.cs` |
| `-lr2AimTest` | flag (open) | Scripted run flag in `AutomationFlags`. | `Assets/LR2/Runtime/Core/LR2RunFlags.cs` |
| `-lr2AdsWallCheck` | flag (open) | Scripted run flag in `AutomationFlags`. | `Assets/LR2/Runtime/Core/LR2RunFlags.cs` |
| `-lr2AdsWalkCheck` | flag (open) | Scripted run flag in `AutomationFlags`. | `Assets/LR2/Runtime/Core/LR2RunFlags.cs` |
| `-lr2ExtrasCheck` | flag (open) | Scripted run flag in `AutomationFlags`. | `Assets/LR2/Runtime/Core/LR2RunFlags.cs` |
| `-lr2FlipGuard` | flag (open) | Scripted run flag in `AutomationFlags`. | `Assets/LR2/Runtime/Core/LR2RunFlags.cs` |
| `-lr2AutoExit` | flag (open) | Scripted run flag in `AutomationFlags`. | `Assets/LR2/Runtime/Core/LR2RunFlags.cs` |
| `-lr2Duration` | open | Scripted run flag in `AutomationFlags`. | `Assets/LR2/Runtime/Core/LR2RunFlags.cs` |
| `-lr2AimLabCheck` | flag (open) | Scripted run flag in `AutomationFlags`. | `Assets/LR2/Runtime/Core/LR2RunFlags.cs` |
| open (`LR2GraphicsCli.PresentCheck`, `PresentDump`, `PresentCheckAt`, `PresentFolder`) | open | Properties read in `LR2FramePresenter.cs` and `LR2PresenterProbe.cs`; exact CLI flag names are open. | `LR2FramePresenter.cs`, `LR2PresenterProbe.cs` |

## Graphics memory

| Name | Values | What it does | File |
| --- | --- | --- | --- |
| open | open | Extract for `LR2GraphicsMemory.cs` is empty. | `Assets/LR2/Runtime/Core/LR2GraphicsMemory.cs` |

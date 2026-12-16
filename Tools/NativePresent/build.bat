@echo off
rem Builds LR2Present.dll and LR2MouseReader.exe into the Unity project. Needs Visual Studio 2022 or newer with the C++ tools.
rem Usage: build.bat [Unity editor folder]    (default: the project's editor version)
setlocal
cd /d "%~dp0"
set "UNITY=%~1"
if "%UNITY%"=="" set "UNITY=C:\Program Files\Unity\Hub\Editor\6000.5.0f1\Editor"
for /f "usebackq delims=" %%i in (`"%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe" -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath`) do set "VS=%%i"
if "%VS%"=="" (echo Visual Studio with C++ was not found & exit /b 1)
call "%VS%\VC\Auxiliary\Build\vcvars64.bat" >nul || exit /b 1
if not exist out mkdir out
for %%f in (Warp Tile Neighbour) do del /q out\LR2Present%%f.h 2>nul
fxc /nologo /T cs_5_1 /E main /O3 /Vn g_Warp /Fh LR2PresentWarp.h LR2PresentWarp.hlsl >nul || exit /b 1
fxc /nologo /T cs_5_1 /E main /O3 /Vn g_Tile /Fh LR2PresentTile.h LR2PresentTiles.hlsl >nul || exit /b 1
fxc /nologo /T cs_5_1 /E main /O3 /D NEIGHBOUR=1 /Vn g_Neighbour /Fh LR2PresentNeighbour.h LR2PresentTiles.hlsl >nul || exit /b 1
set "FLAGS=/nologo /std:c++17 /O2 /MT /EHsc /W4 /wd4100 /wd4505 /DUNICODE /D_UNICODE /utf-8 /Foout\ /Fdout\"
cl %FLAGS% /LD /I "%UNITY%\Data\PluginAPI" LR2Present.cpp /Feout\LR2Present.dll /link d3d12.lib dxgi.lib dxguid.lib dcomp.lib dwmapi.lib user32.lib || exit /b 1
cl %FLAGS% LR2MouseReader.cpp /Feout\LR2MouseReader.exe /link user32.lib /SUBSYSTEM:WINDOWS || exit /b 1
if not exist ..\..\Assets\Plugins\x86_64 mkdir ..\..\Assets\Plugins\x86_64
if not exist ..\..\Assets\StreamingAssets mkdir ..\..\Assets\StreamingAssets
if "%LR2_NO_COPY%"=="" (
copy /y out\LR2Present.dll ..\..\Assets\Plugins\x86_64\ >nul
copy /y out\LR2MouseReader.exe ..\..\Assets\StreamingAssets\ >nul
)
echo built

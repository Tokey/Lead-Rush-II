@echo off
setlocal
cd /d "%~dp0"
for /f "usebackq delims=" %%i in (`"%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe" -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath`) do set "VS=%%i"
call "%VS%\VC\Auxiliary\Build\vcvars64.bat" >nul || exit /b 1
cl /nologo /O2 /fp:fast /openmp:llvm /D_CRT_SECURE_NO_WARNINGS /std:c++17 /EHsc /arch:AVX2 /W3 /wd4244 /wd4305 icon_small.cpp /Feicon_small.exe || exit /b 1
echo built

@echo off
rem Builds LR2Launcher.exe with the .NET Framework 4 compiler that ships with Windows (no SDK needed).
setlocal
cd /d "%~dp0"
"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:winexe /optimize+ /out:LR2Launcher.exe /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Runtime.Serialization.dll LR2Launcher.cs

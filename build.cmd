@echo off
rem Builds bin\AmsiAsmCapture.dll with the C# 5 compiler that ships with
rem .NET Framework 4.8. No Visual Studio or SDK needed.

setlocal
set ROOT=%~dp0
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe
if not exist "%CSC%" (
    echo .NET Framework 4.x csc.exe was not found.
    exit /b 1
)

if not exist "%ROOT%AmsiAsmCapture.snk" (
    powershell -NoProfile -ExecutionPolicy Bypass -File "%ROOT%tools\New-StrongNameKey.ps1" -Path "%ROOT%AmsiAsmCapture.snk" || exit /b 1
)

if not exist "%ROOT%bin" mkdir "%ROOT%bin"

"%CSC%" /nologo /target:library /platform:anycpu /optimize+ /langversion:5 /warn:4 ^
    /keyfile:"%ROOT%AmsiAsmCapture.snk" ^
    /out:"%ROOT%bin\AmsiAsmCapture.dll" ^
    "%ROOT%src\*.cs" || exit /b 1

echo Built %ROOT%bin\AmsiAsmCapture.dll
exit /b 0

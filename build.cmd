@echo off
rem Build ScreenRest.exe using the C# compiler shipped with Windows.
setlocal
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%CSC%" (
    echo .NET Framework 4 csc.exe not found.
    exit /b 1
)
rem The icon is used twice: as the exe's own icon (/win32icon) and as an
rem embedded resource the tray reads at runtime (/resource). Quote the resource
rem argument as a whole; splitting the comma out breaks on paths with spaces
rem or non-ASCII characters.
"%CSC%" /nologo /target:winexe /optimize+ /out:"%~dp0ScreenRest.exe" ^
    /win32icon:"%~dp0app.ico" ^
    "/resource:%~dp0app.ico,ScreenRest.app.ico" ^
    /win32manifest:"%~dp0app.manifest" ^
    /r:System.dll /r:System.Core.dll /r:System.Drawing.dll ^
    /r:System.Management.dll /r:System.Windows.Forms.dll ^
    "%~dp0ScreenRest.cs"
if errorlevel 1 (
    echo Build failed.
    exit /b 1
)
echo Build OK: %~dp0ScreenRest.exe

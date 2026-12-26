@echo off
rem Builds BULY.exe from the sources with the compiler that is part of Windows.
setlocal
cd /d "%~dp0"
if not exist "Core.cs" goto unzip
if not exist "App.cs" goto unzip
if not exist "Live.cs" goto unzip
if not exist "Start.cs" goto unzip
if not exist "Hud.cs" goto unzip
if not exist "Check.cs" goto unzip
if not exist "Update.cs" goto unzip
if not exist "Vault.cs" goto unzip
if not exist "News.cs" goto unzip
if not exist "Engine.cs" goto unzip
if not exist "BULY-icon.txt" goto unzip
if not exist "BulyWide-Bold.ttf" goto unzip
if not exist "BulyWide-BoldItalic.ttf" goto unzip
set "OUT=BULY.exe"
if exist "..\Faceoff.exe" set "OUT=..\BULY.exe"
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%CSC%" goto nocsc
set "ZIP=System.IO.Compression.dll"
set "GAC=%WINDIR%\Microsoft.NET\assembly\GAC_MSIL\System.IO.Compression\v4.0_4.0.0.0__b77a5c561934e089\System.IO.Compression.dll"
if exist "%GAC%" set "ZIP=%GAC%"
"%CSC%" /nologo /codepage:65001 /target:winexe /win32icon:BULY-icon.txt /optimize+ /nowarn:108 /r:System.Web.Extensions.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:"%ZIP%" /resource:BulyWide-Bold.ttf,BulyWide-Bold.ttf /resource:BulyWide-BoldItalic.ttf,BulyWide-BoldItalic.ttf /out:"%OUT%" Core.cs Live.cs Hud.cs Start.cs Check.cs Update.cs Vault.cs Engine.cs News.cs App.cs
if errorlevel 1 goto failed
rem The name of the app in version 1.3 and older
if exist "..\Faceoff.exe" if exist "..\NHL27-Tuner.exe" del /q "..\NHL27-Tuner.exe"
echo.
if exist "..\Faceoff.exe" echo Done. BULY.exe is one folder up, next to Faceoff.exe. Start it.
if not exist "..\Faceoff.exe" echo Done. BULY.exe is in this folder.
goto end
:unzip
echo Some files are missing. Extract the whole ZIP first and run this again.
goto end
:nocsc
echo .NET Framework 4 is missing in Windows. Nothing was built.
goto end
:failed
echo.
echo The build failed. If BULY is open, close it and run this again.
echo If that does not help, send a screenshot of this window.
:end
echo.
pause

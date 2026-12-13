@echo off
rem Dota 设置同步 —— builds DotaSync.exe next to this file (only the .NET Framework that comes with Windows is needed).
rem   build.bat         the program
rem   build.bat test    the self-tests (DotaSyncTest.exe, DotaSyncUiTest.exe; run each with an empty scratch folder as argument)
setlocal
chcp 65001 >nul
set FW=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319
set WPF=%FW%\WPF
set REFS=/r:Microsoft.VisualBasic.dll /r:"%WPF%\PresentationCore.dll" /r:"%WPF%\PresentationFramework.dll" /r:"%WPF%\WindowsBase.dll" /r:"%FW%\System.Xaml.dll"
cd /d "%~dp0"
if /i "%1"=="test" goto test
"%FW%\csc.exe" /nologo /codepage:65001 /optimize+ /target:winexe /win32icon:src\icon.ico /out:DotaSync.exe %REFS% ^
  src\App.cs src\Ui.cs src\Store.cs src\Labels.cs src\Kv.cs
goto end
:test
"%FW%\csc.exe" /nologo /codepage:65001 /optimize+ /target:exe /out:DotaSyncTest.exe /r:Microsoft.VisualBasic.dll ^
  src\Store.cs src\Labels.cs src\Kv.cs tests\SelfTest.cs
if errorlevel 1 goto end
"%FW%\csc.exe" /nologo /codepage:65001 /optimize+ /target:exe /out:DotaSyncUiTest.exe %REFS% ^
  src\Ui.cs src\Store.cs src\Labels.cs src\Kv.cs tests\UiTest.cs
:end
exit /b %errorlevel%

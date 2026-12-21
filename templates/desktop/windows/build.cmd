@echo off
rem Build the Telic desktop overlay for Windows with the C# compiler that ships with Windows (.NET Framework 4.8).
rem Nothing is installed: no SDK, no NuGet, no registry change. The output goes to build\ (not committed).
rem   build.cmd          builds build\TelicDesktop.exe and build\TelicTests.exe
rem   build.cmd test     builds both, then runs the unit cases
setlocal
set "FW=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319"
set "CSC=%FW%\csc.exe"
set "WPF=%FW%\WPF"
set "HERE=%~dp0"
if not exist "%CSC%" (
  echo ERROR: csc.exe not found at %CSC%
  exit /b 2
)
if not exist "%HERE%build" mkdir "%HERE%build"
"%CSC%" -nologo -warnaserror -target:winexe -out:"%HERE%build\TelicDesktop.exe" -win32manifest:"%HERE%app.manifest" ^
  -resource:"%HERE%..\icons.json",icons.json ^
  -r:System.Windows.Forms.dll -r:System.Drawing.dll -r:System.Web.Extensions.dll ^
  -r:"%WPF%\UIAutomationClient.dll" -r:"%WPF%\UIAutomationTypes.dll" -r:"%WPF%\WindowsBase.dll" ^
  "%HERE%src\Core\*.cs" "%HERE%src\App\*.cs"
if errorlevel 1 exit /b 1
"%CSC%" -nologo -warnaserror -target:exe -out:"%HERE%build\TelicTests.exe" ^
  -r:System.Web.Extensions.dll ^
  "%HERE%src\Core\*.cs" "%HERE%tests\CoreTests.cs"
if errorlevel 1 exit /b 1
echo Built: %HERE%build\TelicDesktop.exe
echo Built: %HERE%build\TelicTests.exe
if /i "%~1"=="test" "%HERE%build\TelicTests.exe" "%HERE%..\..\.."
endlocal

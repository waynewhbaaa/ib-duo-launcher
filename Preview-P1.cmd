@echo off
setlocal DisableDelayedExpansion
pushd "%~dp0" || exit /b 1
set "DOTNET_NOLOGO=1"
set "DOTNET_CLI_TELEMETRY_OPTOUT=1"
set "DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE=true"
set "PREVIEW_ARG="
if /i "%~1"=="check" set "PREVIEW_ARG=--check"
set "SDK=%ProgramFiles%\dotnet\dotnet.exe"
if not exist "%SDK%" goto missing
"%SDK%" --list-sdks | "%SystemRoot%\System32\findstr.exe" /b /l /c:"10." >nul
if errorlevel 1 goto missing
echo Building IB Duo / Player UI preview ...
"%SDK%" build "IB-Duo.csproj" -c Player --nologo -v:q --disable-build-servers
if errorlevel 1 goto failed
"%SDK%" "bin\Player\net10.0-windows\IB-Duo-Preview-Player.dll" %PREVIEW_ARG%
if errorlevel 1 goto failed
popd
exit /b 0
:missing
echo Install the Windows x64 .NET 10 SDK from https://dotnet.microsoft.com/download/dotnet/10.0
goto enderror
:failed
echo Preview failed. Read the compiler message above or run the checks from a terminal.
:enderror
popd
if not defined PREVIEW_ARG pause
exit /b 1

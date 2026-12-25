@echo off
setlocal DisableDelayedExpansion
call "%~dp0Preview-P1.cmd" check
if errorlevel 1 goto failed
echo PASS P1
call "%~dp0Preview-Host.cmd" check
if errorlevel 1 goto failed
echo PASS Host
if /i not "%~1"=="quiet" pause
exit /b 0
:failed
echo FAILED - check the layout at 75, 100, 125, 150 and 200 percent.
if /i not "%~1"=="quiet" pause
exit /b 1

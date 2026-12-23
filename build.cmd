@echo off
setlocal
cd /d "%~dp0"

rem build.cmd       : build ClaudeUsageTray.exe roi chay luon (dung tren may ban)
rem build.cmd /ci   : chi build, khong tat/chay app, khong dung man hinh (dung cho GitHub Actions)
set "CI_MODE="
if /i "%~1"=="/ci" set "CI_MODE=1"
title Claude Usage Tray - build

set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%CSC%" (
  echo Khong tim thay csc.exe cua .NET Framework 4.x tren may nay.
  if not defined CI_MODE pause
  exit /b 1
)

rem Tat ban cu (neu dang chay) de ghi de file .exe
if not defined CI_MODE (
  taskkill /im ClaudeUsageTray.exe /f >nul 2>&1
  timeout /t 1 >nul
)

rem Nhung cac bo anh linh vat (assets\mascots\*.png) vao file .exe neu co
set "RES="
for %%N in (meo husky panda lion penguin meo-walk husky-walk panda-walk lion-walk penguin-walk) do if exist "assets\mascots\%%N.png" call set "RES=%%RES%% /resource:assets\mascots\%%N.png,%%N.png"

echo Dang build ClaudeUsageTray.exe ...
"%CSC%" /nologo /codepage:65001 /target:winexe /optimize+ /out:ClaudeUsageTray.exe ^
  /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll /r:System.Security.dll ^
  %RES% /recurse:src\*.cs
if errorlevel 1 (
  echo.
  echo Build LOI. Chup man hinh loi o tren gui lai cho Claude nhe.
  if not defined CI_MODE pause
  exit /b 1
)

if defined CI_MODE (
  echo Build xong: ClaudeUsageTray.exe
  exit /b 0
)

echo Build xong. Dang chay ung dung...
start "" "%~dp0ClaudeUsageTray.exe"
echo.
echo Thanh hien thi nam tren taskbar, canh khay he thong.
timeout /t 5 >nul

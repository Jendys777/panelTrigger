@echo off
echo ===================================================
echo  panelTrigger by bojler - Instalace na lokalni disk C:\
echo ===================================================
echo.
set "SRC=%~dp0"
set "DST=C:\panelTrigger"

if not exist "%DST%" mkdir "%DST%"
robocopy "%SRC%src" "%DST%\src" /E /NFL /NDL /NJH /NJS >nul
robocopy "%SRC%chrome-extension" "%DST%\chrome-extension" /E /NFL /NDL /NJH /NJS >nul
if exist "%SRC%themes" robocopy "%SRC%themes" "%DST%\themes" /E /NFL /NDL /NJH /NJS >nul
if exist "%SRC%custom" robocopy "%SRC%custom" "%DST%\custom" /E /NFL /NDL /NJH /NJS >nul
copy /Y "%SRC%build.ps1" "%DST%\build.ps1" >nul
copy /Y "%SRC%README.md" "%DST%\README.md" >nul
if exist "%SRC%CUSTOM_CSS_CZ.md" copy /Y "%SRC%CUSTOM_CSS_CZ.md" "%DST%\CUSTOM_CSS_CZ.md" >nul
if exist "%SRC%CUSTOM_CSS_EN.md" copy /Y "%SRC%CUSTOM_CSS_EN.md" "%DST%\CUSTOM_CSS_EN.md" >nul

echo Kompiluji panelTrigger.exe primo v %DST%...
powershell -NoProfile -ExecutionPolicy Bypass -File "%DST%\build.ps1"
if errorlevel 1 (
    echo Chyba pri kompilaci!
    pause
    exit /b 1
)

echo.
echo Hotovo! Aplikace je pripravena v: %DST%
echo 1. V Chrome otevri chrome://extensions -^> Nacist rozbalene -^> %DST%\chrome-extension
echo 2. Spust %DST%\panelTrigger.exe
echo.
set /p RUNNOW="Chces panelTrigger.exe rovnou spustit? (a/n): "
if /i "%RUNNOW%"=="a" start "" "%DST%\panelTrigger.exe"

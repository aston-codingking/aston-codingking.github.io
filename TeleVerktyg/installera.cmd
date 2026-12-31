@echo off
setlocal
set "MAL=%APPDATA%\Autodesk\Revit\Addins\2025"
if not exist "%~dp0TeleVerktyg\TeleVerktyg.dll" (
  echo Packa upp hela zip-filen forst. Starta sedan installera.cmd i den uppackade mappen.
  pause
  exit /b 1
)
if not exist "%MAL%\TeleVerktyg" mkdir "%MAL%\TeleVerktyg"
copy /y "%~dp0TeleVerktyg\TeleVerktyg.dll" "%MAL%\TeleVerktyg\TeleVerktyg.dll" >nul
copy /y "%~dp0TeleVerktyg.addin" "%MAL%\TeleVerktyg.addin" >nul

rem Jamfor filerna i stallet for att lita pa felkoden fran copy.
set "OK=1"
fc /b "%~dp0TeleVerktyg\TeleVerktyg.dll" "%MAL%\TeleVerktyg\TeleVerktyg.dll" >nul 2>&1
if errorlevel 1 set "OK=0"
fc /b "%~dp0TeleVerktyg.addin" "%MAL%\TeleVerktyg.addin" >nul 2>&1
if errorlevel 1 set "OK=0"

if "%OK%"=="1" (
  echo Klart. Starta Revit 2025 och valj "Always Load" om Revit fragar om TeleVerktyg.
) else (
  echo Installationen misslyckades. Stang Revit och forsok igen.
)
pause

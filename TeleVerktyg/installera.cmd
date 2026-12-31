@echo off
chcp 65001 >nul
setlocal
set "MAL=%APPDATA%\Autodesk\Revit\Addins\2025"
if not exist "%~dp0TeleVerktyg\TeleVerktyg.dll" (
  echo Packa upp hela zip-filen först och kör installera.cmd från den uppackade mappen.
  goto slut
)
if not exist "%MAL%\TeleVerktyg" mkdir "%MAL%\TeleVerktyg"
copy /y "%~dp0TeleVerktyg\TeleVerktyg.dll" "%MAL%\TeleVerktyg\" >nul || goto fel
copy /y "%~dp0TeleVerktyg.addin" "%MAL%\" >nul || goto fel
echo Klart. Starta Revit 2025 och välj "Always Load" när Revit frågar om TeleVerktyg.
goto slut
:fel
echo Det gick inte att kopiera filerna. Stäng Revit och försök igen.
:slut
pause

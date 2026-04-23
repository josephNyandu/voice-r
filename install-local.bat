@echo off
REM Cree l'exe portable (dotnet publish), copie sous %%LOCALAPPDATA%%\CtrlPModal
REM et ajoute les raccourcis Windows (.lnk) : Menu Demarrer + dossier Demarrage.
REM Options : -NoStartup   (pas de lancement auto a la connexion)
REM           -SkipPublish (reutiliser .\publish\CtrlPModal.exe existant)
cd /d "%~dp0"
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0install-local.ps1" %*
if errorlevel 1 exit /b 1
pause

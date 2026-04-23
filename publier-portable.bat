@echo off
cd /d "%~dp0"
echo Publication win-x64 autonome (un seul .exe)...
dotnet publish -c Release -r win-x64 --self-contained true ^
  -p:PublishSingleFile=true ^
  -p:IncludeNativeLibrariesForSelfExtract=true ^
  -o ".\publish"
echo.
echo Sortie : %~dp0publish\CtrlPModal.exe
pause

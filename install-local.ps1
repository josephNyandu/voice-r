#Requires -Version 5.1
<#
.SYNOPSIS
  Installe CtrlPModal en local (exe + raccourcis Windows).

.DESCRIPTION
  - Publie un exe win-x64 autonome dans %LOCALAPPDATA%\CtrlPModal
  - Crée un raccourci dans le menu Démarrer
  - Par défaut, ajoute un raccourci au dossier Démarrage pour que Ctrl+P global
    reste actif après connexion (l’app doit tourner pour que RegisterHotKey fonctionne).

.PARAMETER NoStartup
  Ne pas ajouter le raccourci au dossier Démarrage Windows.

.PARAMETER SkipPublish
  Ne pas lancer dotnet publish : copie uniquement depuis .\publish\CtrlPModal.exe
  (préalable : exécuter publier-portable.bat ou dotnet publish).
#>
param(
    [switch] $NoStartup,
    [switch] $SkipPublish
)

$ErrorActionPreference = "Stop"

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$installDir = Join-Path $env:LOCALAPPDATA "CtrlPModal"
$exeName = "CtrlPModal.exe"
$publishedExe = Join-Path (Join-Path $root "publish") $exeName
$installedExe = Join-Path $installDir $exeName

function New-ShortcutLnk {
    param(
        [string] $LnkPath,
        [string] $TargetPath,
        [string] $WorkingDirectory,
        [string] $Description
    )
    $shell = New-Object -ComObject WScript.Shell
    $sc = $shell.CreateShortcut($LnkPath)
    $sc.TargetPath = $TargetPath
    $sc.WorkingDirectory = $WorkingDirectory
    if ($Description) { $sc.Description = $Description }
    $sc.Save()
}

Write-Host "CtrlPModal - installation locale" -ForegroundColor Cyan
Write-Host "Dossier cible : $installDir"

if (-not $SkipPublish) {
    if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
        Write-Error "dotnet introuvable dans le PATH. Installez le SDK .NET 8 ou utilisez -SkipPublish après avoir rempli .\publish\"
    }
    Push-Location $root
    try {
        Write-Host "Publication (dotnet publish)..." -ForegroundColor Yellow
        dotnet publish -c Release -r win-x64 --self-contained true `
            -p:PublishSingleFile=true `
            -p:IncludeNativeLibrariesForSelfExtract=true `
            -o (Join-Path $root "publish")
        if (-not (Test-Path $publishedExe)) {
            Write-Error "Publication echouee : fichier absent : $publishedExe"
        }
    }
    finally {
        Pop-Location
    }
}
else {
    if (-not (Test-Path $publishedExe)) {
        Write-Error "Fichier introuvable : $publishedExe (lancez dotnet publish ou publier-portable.bat, ou retirez -SkipPublish)"
    }
}

New-Item -ItemType Directory -Path $installDir -Force | Out-Null
Copy-Item -Path $publishedExe -Destination $installedExe -Force
Write-Host "Executable copie : $installedExe" -ForegroundColor Green

$programs = [Environment]::GetFolderPath("Programs")
$startMenuLnk = Join-Path $programs "CtrlPModal.lnk"
New-ShortcutLnk -LnkPath $startMenuLnk -TargetPath $installedExe -WorkingDirectory $installDir `
    -Description "Station Ctrl+P (raccourci global tant que l'application tourne)"
Write-Host "Raccourci menu Démarrer : $startMenuLnk" -ForegroundColor Green

if (-not $NoStartup) {
    $startup = [Environment]::GetFolderPath("Startup")
    $startupLnk = Join-Path $startup "CtrlPModal.lnk"
    New-ShortcutLnk -LnkPath $startupLnk -TargetPath $installedExe -WorkingDirectory $installDir `
        -Description "Lance CtrlPModal au démarrage de session (Ctrl+P global)"
    Write-Host "Raccourci Démarrage : $startupLnk" -ForegroundColor Green
    Write-Host ""
    Write-Host "Au prochain ouverture de session, l'application demarrera automatiquement." -ForegroundColor DarkGray
    Write-Host "Pour tester tout de suite, lancez : " -NoNewline
    Write-Host "& `"$installedExe`"" -ForegroundColor Yellow
}
else {
    Write-Host "Option -NoStartup : aucun raccourci dans le dossier Démarrage." -ForegroundColor DarkGray
}

Write-Host ""
Write-Host "Raccourci clavier global : Ctrl+P (API RegisterHotKey). Actif tant que ce programme est en cours d'execution." -ForegroundColor Cyan
Write-Host "Si Ctrl+P ne reagit pas, un autre logiciel utilise peut-etre deja ce raccourci." -ForegroundColor DarkGray

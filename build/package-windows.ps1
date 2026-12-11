<#
.SYNOPSIS
    Scrimshot'un Windows kurulum dosyasını (Inno Setup) ve taşınabilir .exe'sini üretir.

.EXAMPLE
    pwsh -File build/package-windows.ps1
    pwsh -File build/package-windows.ps1 -Version 0.2.0 -AppUrl https://github.com/kullanici/scrimshot
#>
param(
    [string]$Version,
    [string]$AppUrl = 'https://github.com/soldierdem/scrimshot',
    [string]$Iscc
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$project = Join-Path $root 'src/Scrimshot.Windows/Scrimshot.Windows.csproj'
if (-not $Version) {
    $Version = ([xml](Get-Content $project)).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1
}

if (-not $Iscc) {
    $candidates = @(
        (Get-Command ISCC.exe -ErrorAction SilentlyContinue).Source,
        (Join-Path $env:LOCALAPPDATA 'Programs\Inno Setup 6\ISCC.exe'),
        (Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 6\ISCC.exe'),
        (Join-Path $env:ProgramFiles 'Inno Setup 6\ISCC.exe')
    ) | Where-Object { $_ -and (Test-Path $_) }
    $Iscc = $candidates | Select-Object -First 1
    if (-not $Iscc) { throw 'Inno Setup 6 bulunamadı. Kurmak için: winget install JRSoftware.InnoSetup' }
}

& (Join-Path $PSScriptRoot 'publish.ps1') -Mode FrameworkDependent -Version $Version
$exe = Join-Path $root 'artifacts\win-x64-frameworkdependent\Scrimshot.exe'

$outDir = Join-Path $root 'artifacts\release'
New-Item -ItemType Directory -Force $outDir | Out-Null
Copy-Item $exe (Join-Path $outDir "Scrimshot-$Version-portable.exe") -Force

Write-Host "Kurulum dosyası derleniyor ($Version)" -ForegroundColor Cyan
& $Iscc /Q "/DAppVersion=$Version" "/DAppUrl=$AppUrl" (Join-Path $PSScriptRoot 'scrimshot.iss')
if ($LASTEXITCODE -ne 0) { throw "ISCC başarısız (çıkış kodu $LASTEXITCODE)." }

Get-ChildItem $outDir -Filter "Scrimshot-$Version-*.exe" | ForEach-Object {
    Write-Host ("Tamamlandı: {0} ({1} MB)" -f $_.FullName, [math]::Round($_.Length / 1MB, 1)) -ForegroundColor Green
}

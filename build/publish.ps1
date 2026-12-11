<#
.SYNOPSIS
    Scrimshot'u tek bir .exe olarak yayınlar.

.PARAMETER Mode
    FrameworkDependent (varsayılan): ~25 MB, en düşük bellek. .NET 8 Desktop Runtime gerektirir
                                     (https://dotnet.microsoft.com/download/dotnet/8.0 → ".NET Desktop Runtime").
    SelfContained                  : .NET kurulu olmayan makinelerde de çalışır (~220 MB, ReadyToRun ile hızlı açılış).

.PARAMETER Compress
    Yalnızca SelfContained için: dosyayı ~85 MB'a sıkıştırır. Bedeli: derlemeler açılışta belleğe
    açıldığı için arka plan bellek kullanımı ~130 MB artar. Düşük RAM hedefi için önerilmez.

.PARAMETER Version
    Sürüm numarası (varsayılan: projedeki <Version>).

.PARAMETER Runtime
    win-x64 veya win-arm64.

.EXAMPLE
    pwsh -File build/publish.ps1
    pwsh -File build/publish.ps1 -Mode SelfContained
    pwsh -File build/publish.ps1 -Mode SelfContained -Compress
#>
param(
    [ValidateSet('FrameworkDependent', 'SelfContained')]
    [string]$Mode = 'FrameworkDependent',
    [switch]$Compress,
    [ValidateSet('win-x64', 'win-arm64')]
    [string]$Runtime = 'win-x64',
    [string]$Configuration = 'Release',
    [string]$Version
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$project = Join-Path $root 'src\Scrimshot.Windows\Scrimshot.Windows.csproj'
$suffix = $Mode.ToLowerInvariant() + $(if ($Compress) { '-compressed' } else { '' })
$out = Join-Path $root "artifacts\$Runtime-$suffix"

if (Test-Path $out) { Remove-Item -Recurse -Force $out }

$publishArgs = @(
    'publish', $project,
    '-c', $Configuration,
    '-r', $Runtime,
    '-o', $out,
    '-p:PublishSingleFile=true',
    '-p:DebugType=none',
    '-p:GenerateDocumentationFile=false'
)
if ($Version) { $publishArgs += "-p:Version=$Version" }

if ($Mode -eq 'SelfContained') {
    $publishArgs += '--self-contained=true'
    $publishArgs += '-p:IncludeNativeLibrariesForSelfExtract=true'
    $publishArgs += '-p:PublishReadyToRun=true'
    if ($Compress) { $publishArgs += '-p:EnableCompressionInSingleFile=true' }
}
else {
    # Not: .NET 8'de framework-dependent tek dosya + ReadyToRun birleşimi açılışta çöküyor
    # (coreclr FailFast 0xC0000602); bu yüzden bu modda ReadyToRun kapalı.
    $publishArgs += '--self-contained=false'
    $publishArgs += '-p:PublishReadyToRun=false'
    if ($Compress) { Write-Warning '-Compress yalnızca SelfContained modunda geçerlidir; yok sayıldı.' }
}

Write-Host "Scrimshot yayınlanıyor → $out ($Mode, $Runtime)" -ForegroundColor Cyan
& dotnet @publishArgs
if ($LASTEXITCODE -ne 0) { throw "dotnet publish başarısız (çıkış kodu $LASTEXITCODE)." }

$exe = Join-Path $out 'Scrimshot.exe'
$size = [math]::Round((Get-Item $exe).Length / 1MB, 1)
Write-Host "Tamamlandı: $exe ($size MB)" -ForegroundColor Green

<#
.SYNOPSIS
    Scrimshot'un Linux sürümünü yayınlar ve .deb ile taşınabilir .tar.gz paketlerini üretir.

.DESCRIPTION
    dpkg-deb gerektirmez: .deb (ar arşivi + control.tar.gz + data.tar.gz) doğrudan .NET ile yazılır,
    bu yüzden Windows'ta da, Linux'ta da (pwsh 7.4+) aynı şekilde çalışır. Uygulama self-contained
    yayınlanır (.NET kurulu olması gerekmez) ve /opt/scrimshot altına kurulur; /usr/bin/scrimshot bir
    sembolik bağlantıdır.

.EXAMPLE
    pwsh -File build/package-linux.ps1
    pwsh -File build/package-linux.ps1 -Version 0.2.0 -Maintainer "Ad Soyad <ad@example.com>"
#>
param(
    [string]$Version,
    [ValidateSet('linux-x64', 'linux-arm64')]
    [string]$Runtime = 'linux-x64',
    [string]$Maintainer = 'Scrimshot <89583529+soldierdem@users.noreply.github.com>',
    [string]$Homepage = 'https://github.com/soldierdem/scrimshot',
    [string]$Configuration = 'Release',
    [switch]$SkipPublish
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$project = Join-Path $root 'src/Scrimshot.Linux/Scrimshot.Linux.csproj'
if (-not $Version) {
    $Version = ([xml](Get-Content $project)).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1
}

$arch = if ($Runtime -eq 'linux-arm64') { 'arm64' } else { 'amd64' }
$publishDir = Join-Path $root "artifacts/$Runtime"
$outDir = Join-Path $root 'artifacts/release'
New-Item -ItemType Directory -Force $outDir | Out-Null

if (-not $SkipPublish) {
    if (Test-Path $publishDir) { Remove-Item -Recurse -Force $publishDir }
    Write-Host "Linux sürümü yayınlanıyor → $publishDir ($Runtime, $Version)" -ForegroundColor Cyan
    & dotnet publish $project -c $Configuration -r $Runtime --self-contained true -o $publishDir `
        "-p:Version=$Version" -p:DebugType=none -p:GenerateDocumentationFile=false
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish başarısız (çıkış kodu $LASTEXITCODE)." }
}

# LTTng izleme sağlayıcısı isteğe bağlıdır ve liblttng-ust gerektirir; paketlenmez.
Remove-Item (Join-Path $publishDir 'libcoreclrtraceptprovider.so') -ErrorAction SilentlyContinue
Copy-Item (Join-Path $root 'src/Scrimshot.Linux/Assets/icons/scrimshot-256.png') (Join-Path $publishDir 'scrimshot.png') -Force

# ---------------------------------------------------------------- dosya düzeni

$desktopEntry = @"
[Desktop Entry]
Type=Application
Name=Scrimshot
GenericName=Screenshot Tool
GenericName[tr]=Ekran Görüntüsü Aracı
Comment=Select an area, annotate, copy, save, pin, OCR or search it
Comment[tr]=Alan seç, işaretle, kopyala, kaydet, sabitle, metnini oku veya ara
Exec=scrimshot
Icon=scrimshot
Terminal=false
Categories=Graphics;Utility;
Keywords=screenshot;capture;snip;annotate;ocr;ekran;görüntü;
StartupNotify=false
Actions=Capture;Settings;

[Desktop Action Capture]
Name=Take Screenshot
Name[tr]=Ekran görüntüsü al
Exec=scrimshot --capture

[Desktop Action Settings]
Name=Settings
Name[tr]=Ayarlar
Exec=scrimshot --settings
"@

$copyright = @"
Format: https://www.debian.org/doc/packaging-manuals/copyright-format/1.0/
Upstream-Name: Scrimshot
Source: $Homepage

Files: *
Copyright: Scrimshot contributors
License: MIT
 Permission is hereby granted, free of charge, to any person obtaining a copy
 of this software and associated documentation files (the "Software"), to deal
 in the Software without restriction, including without limitation the rights
 to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
 copies of the Software, and to permit persons to whom the Software is
 furnished to do so, subject to the following conditions:
 .
 The above copyright notice and this permission notice shall be included in all
 copies or substantial portions of the Software.
 .
 THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
 IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
 FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
 AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
 LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
 OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
 SOFTWARE.
 .
 The bundled .NET runtime, Avalonia, SkiaSharp and HarfBuzzSharp are MIT licensed.
"@

# Paket içindeki her girdi: yol (./ ile başlar), tür, izin, içerik (bayt) veya bağlantı hedefi
$entries = [System.Collections.Generic.List[object]]::new()
$dirs = [System.Collections.Generic.SortedSet[string]]::new([StringComparer]::Ordinal)

function Add-Dirs([string]$path) {
    $parts = $path.TrimStart('.', '/').Split('/')
    for ($i = 1; $i -lt $parts.Length; $i++) { [void]$dirs.Add('./' + ($parts[0..($i - 1)] -join '/') + '/') }
}

function Add-File([string]$path, [byte[]]$bytes, [int]$mode) {
    Add-Dirs $path
    $entries.Add([pscustomobject]@{ Path = $path; Bytes = $bytes; Mode = $mode; Link = $null })
}

function Add-Link([string]$path, [string]$target) {
    Add-Dirs $path
    $entries.Add([pscustomobject]@{ Path = $path; Bytes = $null; Mode = 0x1FF; Link = $target })
}

$utf8 = [System.Text.UTF8Encoding]::new($false)
$executables = @('scrimshot', 'createdump')
foreach ($file in Get-ChildItem $publishDir -Recurse -File) {
    $rel = [System.IO.Path]::GetRelativePath($publishDir, $file.FullName).Replace('\', '/')
    $mode = if ($executables -contains $rel -or $rel.EndsWith('.so')) { 0x1ED } else { 0x1A4 }   # 0755 / 0644
    Add-File "./opt/scrimshot/$rel" ([System.IO.File]::ReadAllBytes($file.FullName)) $mode
}

Add-Link './usr/bin/scrimshot' '/opt/scrimshot/scrimshot'
Add-File './usr/share/applications/scrimshot.desktop' $utf8.GetBytes($desktopEntry.Replace("`r`n", "`n") + "`n") 0x1A4
foreach ($size in 16, 24, 32, 48, 64, 128, 256, 512) {
    $png = [System.IO.File]::ReadAllBytes((Join-Path $root "src/Scrimshot.Linux/Assets/icons/scrimshot-$size.png"))
    Add-File "./usr/share/icons/hicolor/${size}x${size}/apps/scrimshot.png" $png 0x1A4
}
Add-File './usr/share/doc/scrimshot/copyright' $utf8.GetBytes($copyright.Replace("`r`n", "`n") + "`n") 0x1A4

# ---------------------------------------------------------------- tar yardımcıları

$mtime = [DateTimeOffset]::UtcNow

function New-TarGz([scriptblock]$fill) {
    $ms = [System.IO.MemoryStream]::new()
    $gz = [System.IO.Compression.GZipStream]::new($ms, [System.IO.Compression.CompressionLevel]::SmallestSize, $true)
    $tar = [System.Formats.Tar.TarWriter]::new($gz, [System.Formats.Tar.TarEntryFormat]::Gnu, $true)
    & $fill $tar
    $tar.Dispose(); $gz.Dispose()
    return , $ms.ToArray()
}

function Write-TarEntry($tar, [string]$path, [System.Formats.Tar.TarEntryType]$type, [int]$mode, [byte[]]$bytes, [string]$link) {
    $e = [System.Formats.Tar.GnuTarEntry]::new($type, $path)
    $e.Mode = [System.IO.UnixFileMode]$mode
    $e.Uid = 0; $e.Gid = 0; $e.UserName = 'root'; $e.GroupName = 'root'
    $e.ModificationTime = $mtime
    if ($link) { $e.LinkName = $link }
    if ($bytes) { $e.DataStream = [System.IO.MemoryStream]::new($bytes) }
    $tar.WriteEntry($e)
}

# ---------------------------------------------------------------- data.tar.gz

$data = New-TarGz {
    param($tar)
    Write-TarEntry $tar './' Directory 0x1ED $null $null
    foreach ($d in $dirs) { Write-TarEntry $tar $d Directory 0x1ED $null $null }
    foreach ($e in $entries) {
        if ($e.Link) { Write-TarEntry $tar $e.Path SymbolicLink $e.Mode $null $e.Link }
        else { Write-TarEntry $tar $e.Path RegularFile $e.Mode $e.Bytes $null }
    }
}

# ---------------------------------------------------------------- control.tar.gz

$installedKb = [math]::Ceiling((($entries | Where-Object Bytes | ForEach-Object { $_.Bytes.Length } | Measure-Object -Sum).Sum) / 1024)
$md5 = [System.Security.Cryptography.MD5]::Create()
$md5sums = ($entries | Where-Object Bytes | ForEach-Object {
        ([Convert]::ToHexString($md5.ComputeHash($_.Bytes)).ToLowerInvariant()) + '  ' + $_.Path.Substring(2)
    }) -join "`n"

$control = @"
Package: scrimshot
Version: $Version
Architecture: $arch
Maintainer: $Maintainer
Installed-Size: $installedKb
Depends: libc6 (>= 2.27), libgcc-s1 | libgcc1, libstdc++6, zlib1g, libssl3 | libssl3t64 | libssl1.1, libx11-6, libxcb1, libxrandr2, libxi6, libxcursor1, libxext6, libice6, libsm6, libfontconfig1, libfreetype6
Recommends: xdg-desktop-portal, xclip, wl-clipboard, libnotify-bin, xdg-utils, tesseract-ocr, tesseract-ocr-tur, tesseract-ocr-eng
Suggests: gnome-shell-extension-appindicator
Section: graphics
Priority: optional
Homepage: $Homepage
Description: Fast, minimal screenshot tool with annotation, OCR and web search
 Scrimshot freezes the screen, lets you drag a region and annotate it with
 rectangles, arrows, lines, pen, highlighter, text, step numbers, blur and
 pixelate. Copy to the clipboard, save as PNG/JPG, pin on top of other
 windows, extract text with Tesseract OCR, or search the region with Google
 Lens and the recognized text with your search engine.
 .
 Works on X11 (global hotkey) and Wayland (xdg-desktop-portal; bind
 "scrimshot --capture" to a key in your desktop settings).
"@

$postinst = @"
#!/bin/sh
set -e
if command -v gtk-update-icon-cache >/dev/null 2>&1; then
    gtk-update-icon-cache -q -t -f /usr/share/icons/hicolor || true
fi
if command -v update-desktop-database >/dev/null 2>&1; then
    update-desktop-database -q /usr/share/applications || true
fi
exit 0
"@

$postrm = @"
#!/bin/sh
set -e
if [ "`$1" = "remove" ] || [ "`$1" = "purge" ]; then
    if command -v gtk-update-icon-cache >/dev/null 2>&1; then
        gtk-update-icon-cache -q -t -f /usr/share/icons/hicolor || true
    fi
    if command -v update-desktop-database >/dev/null 2>&1; then
        update-desktop-database -q /usr/share/applications || true
    fi
fi
exit 0
"@

function Lf([string]$s) { $utf8.GetBytes($s.Replace("`r`n", "`n").TrimEnd("`n") + "`n") }

$controlTar = New-TarGz {
    param($tar)
    Write-TarEntry $tar './' Directory 0x1ED $null $null
    Write-TarEntry $tar './control' RegularFile 0x1A4 (Lf $control) $null
    Write-TarEntry $tar './md5sums' RegularFile 0x1A4 (Lf $md5sums) $null
    Write-TarEntry $tar './postinst' RegularFile 0x1ED (Lf $postinst) $null
    Write-TarEntry $tar './postrm' RegularFile 0x1ED (Lf $postrm) $null
}

# ---------------------------------------------------------------- ar arşivi (.deb)

$debPath = Join-Path $outDir "scrimshot_${Version}_$arch.deb"
$fs = [System.IO.File]::Create($debPath)
$ascii = [System.Text.Encoding]::ASCII
$fs.Write($ascii.GetBytes("!<arch>`n"))
$stamp = $mtime.ToUnixTimeSeconds().ToString()
foreach ($member in @(
        @{ Name = 'debian-binary'; Bytes = $ascii.GetBytes("2.0`n") },
        @{ Name = 'control.tar.gz'; Bytes = $controlTar },
        @{ Name = 'data.tar.gz'; Bytes = $data })) {
    $header = $member.Name.PadRight(16) + $stamp.PadRight(12) + '0'.PadRight(6) + '0'.PadRight(6) + '100644'.PadRight(8) + $member.Bytes.Length.ToString().PadRight(10) + '`' + "`n"
    if ($header.Length -ne 60) { throw "ar başlığı 60 bayt değil: $($header.Length)" }
    $fs.Write($ascii.GetBytes($header))
    $fs.Write($member.Bytes)
    if ($member.Bytes.Length % 2 -eq 1) { $fs.WriteByte(10) }
}
$fs.Dispose()

# ---------------------------------------------------------------- taşınabilir tar.gz

$tarName = "scrimshot-$Version-$Runtime"
$tarPath = Join-Path $outDir "$tarName.tar.gz"
$portable = New-TarGz {
    param($tar)
    Write-TarEntry $tar "$tarName/" Directory 0x1ED $null $null
    $subdirs = Get-ChildItem $publishDir -Recurse -Directory | ForEach-Object { [System.IO.Path]::GetRelativePath($publishDir, $_.FullName).Replace('\', '/') }
    foreach ($d in $subdirs) { Write-TarEntry $tar "$tarName/$d/" Directory 0x1ED $null $null }
    foreach ($file in Get-ChildItem $publishDir -Recurse -File) {
        $rel = [System.IO.Path]::GetRelativePath($publishDir, $file.FullName).Replace('\', '/')
        $mode = if ($executables -contains $rel -or $rel.EndsWith('.so')) { 0x1ED } else { 0x1A4 }
        Write-TarEntry $tar "$tarName/$rel" RegularFile $mode ([System.IO.File]::ReadAllBytes($file.FullName)) $null
    }
    Write-TarEntry $tar "$tarName/scrimshot.desktop" RegularFile 0x1A4 (Lf $desktopEntry) $null
}
[System.IO.File]::WriteAllBytes($tarPath, $portable)

$debMb = [math]::Round((Get-Item $debPath).Length / 1MB, 1)
$tarMb = [math]::Round((Get-Item $tarPath).Length / 1MB, 1)
Write-Host "Tamamlandı: $debPath ($debMb MB)" -ForegroundColor Green
Write-Host "Tamamlandı: $tarPath ($tarMb MB)" -ForegroundColor Green

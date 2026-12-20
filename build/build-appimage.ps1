#Requires -Version 5.1
# Builds KillerPDF-x86_64.AppImage, the Linux edition in one file with its own .NET. Needs WSL with squashfs-tools.
param(
    [string]$Configuration = 'Release',
    [string]$OutputDir,
    # Where the build goes. Nothing is left in the repository except the finished file.
    [string]$WorkDir = (Join-Path ([IO.Path]::GetTempPath()) 'KillerPDF-appimage'),
    [string]$Python = 'python',
    # The starter that goes in front: see third_party\AppImage\VENDORING.md.
    [string]$Runtime,
    # Stops before packing and leaves the AppDir in WorkDir.
    [switch]$AppDirOnly
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$projectDir = Split-Path -Parent $PSScriptRoot
$source = Join-Path $projectDir 'Linux\AppImage'
if (-not $OutputDir) { $OutputDir = Join-Path $projectDir "bin\$Configuration\linux-x64\publish" }
if (-not $Runtime) { $Runtime = Join-Path $projectDir 'third_party\AppImage\runtime-x86_64' }
if ((Get-FileHash -LiteralPath $Runtime -Algorithm SHA256).Hash -ne '2fca8b443c92510f1483a883f60061ad09b46b978b2631c807cd873a47ec260d') {
    throw "The AppImage starter is not the one this build was checked with: $Runtime"
}

function ConvertTo-WslPath([string]$Path) {
    $full = [IO.Path]::GetFullPath($Path)
    '/mnt/' + $full.Substring(0, 1).ToLowerInvariant() + $full.Substring(2).Replace('\', '/')
}

$appDir = Join-Path $WorkDir 'AppDir'
$app = Join-Path $appDir 'usr\lib\killerpdf'
if (Test-Path -LiteralPath $appDir) { Remove-Item -LiteralPath $appDir -Recurse -Force }
New-Item -ItemType Directory -Force -Path $app | Out-Null

& dotnet publish (Join-Path $projectDir 'Linux\KillerPDF.Linux.csproj') -c $Configuration -r linux-x64 --self-contained true `
    --artifacts-path (Join-Path $WorkDir 'artifacts') -o $app `
    "-p:PythonExe=$Python" -p:PublishReadyToRun=true -p:DebugType=none -p:DebugSymbols=false -v q '-clp:NoSummary;ErrorsOnly'
if ($LASTEXITCODE -ne 0) { throw 'The Linux publish failed.' }

# What no Linux desktop runs: the Windows JPEG 2000 library, the engine's documentation, and .NET's crash dump and debugger parts.
foreach ($name in 'openjp2.dll', 'KillerPdf.Engine.xml', 'createdump', 'libmscordbi.so', 'libmscordaccore.so', 'libcoreclrtraceptprovider.so') {
    $path = Join-Path $app $name
    if ([IO.File]::Exists($path)) { [IO.File]::Delete($path) }
}
foreach ($name in 'KillerPDF', 'KillerPDF.dll', 'KillerPdf.Engine.dll', 'libopenjp2.so', 'libtesseract.so', 'libSkiaSharp.so', 'libHarfBuzzSharp.so', 'libonnxruntime.so', 'libcoreclr.so') {
    if (-not [IO.File]::Exists((Join-Path $app $name))) { throw "The publish left out $name." }
}

# The notices each bundled package came with, read from the list of what was bundled.
$licenses = Join-Path $appDir 'usr\share\doc\killerpdf'
New-Item -ItemType Directory -Force -Path $licenses | Out-Null
Copy-Item (Join-Path $projectDir 'LICENSE'), (Join-Path $projectDir 'engine\THIRD-PARTY-NOTICES.txt'), (Join-Path $source 'THIRD-PARTY-NOTICES-LINUX.txt') $licenses
Copy-Item (Join-Path $projectDir 'third_party\AppImage\LICENSE.txt') (Join-Path $licenses 'appimage-runtime-LICENSE.txt')
Copy-Item (Join-Path $projectDir 'third_party\Tesseract\LICENSE-tesseract.txt'), (Join-Path $projectDir 'third_party\Tesseract\LICENSE-leptonica.txt') $licenses
$packages = if ($env:NUGET_PACKAGES) { $env:NUGET_PACKAGES } else { Join-Path $env:USERPROFILE '.nuget\packages' }
$deps = [IO.File]::ReadAllText((Join-Path $app 'KillerPDF.deps.json')) | ConvertFrom-Json
foreach ($library in $deps.libraries.PSObject.Properties) {
    if ($library.Value.type -notin 'package', 'runtimepack') { continue }
    $id, $version = ($library.Name -replace '^runtimepack\.', '').ToLowerInvariant() -split '/'
    $folder = Join-Path $packages "$id\$version"
    if (-not (Test-Path -LiteralPath $folder)) { continue }
    foreach ($notice in Get-ChildItem -LiteralPath $folder -File | Where-Object Name -Match '^(LICENSE|THIRD-PARTY|ThirdParty)') {
        Copy-Item -LiteralPath $notice.FullName (Join-Path $licenses "$id-$($notice.Name)")
    }
}

$id = 'net.killerpdf.KillerPDF'
foreach ($folder in 'usr\share\applications', 'usr\share\metainfo', 'usr\share\icons\hicolor\256x256\apps') {
    New-Item -ItemType Directory -Force -Path (Join-Path $appDir $folder) | Out-Null
}
$version = [Diagnostics.FileVersionInfo]::GetVersionInfo((Join-Path $app 'KillerPDF.dll')).ProductVersion
$entry = [IO.File]::ReadAllText((Join-Path $source "$id.desktop")).Replace("`r", '') + "X-AppImage-Version=$version`n"
$plain = New-Object Text.UTF8Encoding $false
[IO.File]::WriteAllText((Join-Path $appDir "$id.desktop"), $entry, $plain)
[IO.File]::WriteAllText((Join-Path $appDir "usr\share\applications\$id.desktop"), $entry, $plain)
# The shell that runs this one does not forgive a Windows line ending.
[IO.File]::WriteAllText((Join-Path $appDir 'AppRun'), [IO.File]::ReadAllText((Join-Path $source 'AppRun')).Replace("`r", ''), $plain)
Copy-Item (Join-Path $source "$id.metainfo.xml") (Join-Path $appDir 'usr\share\metainfo')
Copy-Item (Join-Path $projectDir 'Resources\kp-icon.png') (Join-Path $appDir "$id.png")
Copy-Item (Join-Path $projectDir 'Resources\kp-icon.png') (Join-Path $appDir "usr\share\icons\hicolor\256x256\apps\$id.png")
if ($AppDirOnly) { Write-Host "AppDir for $version`: $appDir"; return }

New-Item -ItemType Directory -Force -Path $OutputDir | Out-Null
$output = Join-Path $OutputDir 'KillerPDF-x86_64.AppImage'
$script = [IO.File]::ReadAllText((Join-Path $source 'pack.sh')).Replace("`r", '')
$packer = Join-Path $WorkDir 'pack.sh'
[IO.File]::WriteAllText($packer, $script, $plain)
& wsl.exe --exec bash (ConvertTo-WslPath $packer) (ConvertTo-WslPath $appDir) (ConvertTo-WslPath $Runtime) (ConvertTo-WslPath $output)
if ($LASTEXITCODE -ne 0) { throw 'Packing the AppImage failed.' }
$hash = (Get-FileHash -LiteralPath $output -Algorithm SHA256).Hash.ToLowerInvariant()
Write-Host ("KillerPDF {0}: {1} ({2:N1} MB)" -f $version, $output, ((Get-Item -LiteralPath $output).Length / 1MB))
Write-Host "SHA-256: $hash"

#Requires -Version 5.1
# Builds killerpdf_<version>_amd64.deb for Debian, Ubuntu and their relatives. Needs WSL with dpkg and binutils.
param(
    [string]$Configuration = 'Release',
    [string]$OutputDir,
    # Where the build goes. Nothing is left in the repository except the finished file.
    [string]$WorkDir = (Join-Path ([IO.Path]::GetTempPath()) 'KillerPDF-deb'),
    [string]$Python = 'python'
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$projectDir = Split-Path -Parent $PSScriptRoot
if (-not $OutputDir) { $OutputDir = Join-Path $projectDir "bin\$Configuration\linux-x64\publish" }

function ConvertTo-WslPath([string]$Path) {
    $full = [IO.Path]::GetFullPath($Path)
    '/mnt/' + $full.Substring(0, 1).ToLowerInvariant() + $full.Substring(2).Replace('\', '/')
}

# The package and the AppImage hold the same files.
& (Join-Path $PSScriptRoot 'build-appimage.ps1') -Configuration $Configuration -WorkDir $WorkDir -Python $Python -AppDirOnly
$appDir = Join-Path $WorkDir 'AppDir'
$version = [Diagnostics.FileVersionInfo]::GetVersionInfo((Join-Path $appDir 'usr\lib\killerpdf\KillerPDF.dll')).ProductVersion

New-Item -ItemType Directory -Force -Path $OutputDir | Out-Null
$output = Join-Path $OutputDir "killerpdf_${version}_amd64.deb"
# The shell that runs this one does not forgive a Windows line ending.
$packer = Join-Path $WorkDir 'pack-deb.sh'
[IO.File]::WriteAllText($packer, [IO.File]::ReadAllText((Join-Path $projectDir 'Linux\Deb\pack.sh')).Replace("`r", ''), (New-Object Text.UTF8Encoding $false))
& wsl.exe --exec bash (ConvertTo-WslPath $packer) (ConvertTo-WslPath $appDir) $version (ConvertTo-WslPath $output)
if ($LASTEXITCODE -ne 0) { throw 'Packing the .deb failed.' }
$hash = (Get-FileHash -LiteralPath $output -Algorithm SHA256).Hash.ToLowerInvariant()
Write-Host ("KillerPDF {0}: {1} ({2:N1} MB)" -f $version, $output, ((Get-Item -LiteralPath $output).Length / 1MB))
Write-Host "SHA-256: $hash"

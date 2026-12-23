#Requires -Version 5.1
# Builds the Linux packages that hold the AppDir's files in /usr/lib/killerpdf:
#   KillerPDF-linux-amd64.deb       for Debian, Ubuntu and their relatives
#   KillerPDF-linux-x86_64.rpm      for Fedora, openSUSE Leap 16 and their relatives
#   KillerPDF-linux-x86_64.tar.gz   a KillerPDF folder that runs where it is unpacked
# The names carry no version, so links to releases/latest/download/<name> never go stale.
# Needs WSL with dpkg, binutils, rpm (rpmbuild, rpm2cpio), cpio and gzip.
param(
    [string]$Configuration = 'Release',
    [string]$OutputDir,
    # Where the build goes. Nothing is left in the repository except the finished file.
    [string]$WorkDir = (Join-Path ([IO.Path]::GetTempPath()) 'KillerPDF-deb'),
    [string]$Python = 'python',
    # Packs the AppDir that build-appimage.ps1 just left in WorkDir instead of building the app again.
    [switch]$PackOnly,
    # Also checks the finished packages with Linux\test-packages.sh. test.ps1 asks for it, and a release doesn't.
    [switch]$Check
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
if (-not $PackOnly) { & (Join-Path $PSScriptRoot 'build-appimage.ps1') -Configuration $Configuration -WorkDir $WorkDir -Python $Python -AppDirOnly }
$appDir = Join-Path $WorkDir 'AppDir'
$version = [Diagnostics.FileVersionInfo]::GetVersionInfo((Join-Path $appDir 'usr\lib\killerpdf\KillerPDF.dll')).ProductVersion

New-Item -ItemType Directory -Force -Path $OutputDir | Out-Null
foreach ($tool in 'rpmbuild', 'rpm2cpio', 'cpio', 'gzip') {
    & wsl.exe --exec which $tool | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "WSL did not find $tool. The Linux packages need the rpm, cpio and gzip packages there." }
}
# The package, the RPM and the tarball are made from the same files, and each name goes with its packer.
$packages = [ordered]@{
    'KillerPDF-linux-amd64.deb'      = 'Linux\Deb\pack.sh'
    'KillerPDF-linux-x86_64.rpm'     = 'Linux\Rpm\pack.sh'
    'KillerPDF-linux-x86_64.tar.gz'  = 'Linux\Tarball\pack.sh'
}
$deb = Join-Path $OutputDir 'KillerPDF-linux-amd64.deb'
# The file managers' right-click entries go beside the packers, which Linux gets on their own (Linux\Deb\pack.sh).
$menus = Join-Path $WorkDir 'FileManager'
if (Test-Path -LiteralPath $menus) { Remove-Item -LiteralPath $menus -Recurse -Force }
Copy-Item -LiteralPath (Join-Path $projectDir 'Linux\FileManager') -Destination $menus -Recurse
# Names from older runs, which carried the version, must not ride along with this run's files.
Get-ChildItem -LiteralPath $OutputDir -File | Where-Object { $_.Name -match '^killerpdf[_-].*\.(deb|rpm|tar\.gz)$' } | Remove-Item -Force
foreach ($name in $packages.Keys) {
    $output = Join-Path $OutputDir $name
    # An older file must not stand in for one this run did not make.
    if ([IO.File]::Exists($output)) { [IO.File]::Delete($output) }
    # The shell that runs this one does not forgive a Windows line ending.
    $packer = Join-Path $WorkDir ('pack-' + ($packages[$name] -split '\\')[1] + '.sh')
    [IO.File]::WriteAllText($packer, [IO.File]::ReadAllText((Join-Path $projectDir $packages[$name])).Replace("`r", ''), (New-Object Text.UTF8Encoding $false))
    # The AppDir goes to the .deb's packer, and the .deb goes to the others.
    $packed = if ($name -eq 'KillerPDF-linux-amd64.deb') { $appDir } else { $deb }
    & wsl.exe --exec bash (ConvertTo-WslPath $packer) (ConvertTo-WslPath $packed) $version (ConvertTo-WslPath $output)
    if ($LASTEXITCODE -ne 0) { throw "Packing $name failed." }
    if (-not [IO.File]::Exists($output)) { throw "Packing $name left no file." }
}

# The checks run on Linux, from copies of the files, and install nothing.
if ($Check) {
    $tester = Join-Path $WorkDir 'test-packages.sh'
    [IO.File]::WriteAllText($tester, [IO.File]::ReadAllText((Join-Path $projectDir 'Linux\test-packages.sh')).Replace("`r", ''), (New-Object Text.UTF8Encoding $false))
    & wsl.exe --exec bash (ConvertTo-WslPath $tester) (ConvertTo-WslPath $OutputDir) $version
    if ($LASTEXITCODE -ne 0) { throw 'The Linux package checks failed. Their output is above.' }
}

foreach ($name in $packages.Keys) {
    $output = Join-Path $OutputDir $name
    $hash = (Get-FileHash -LiteralPath $output -Algorithm SHA256).Hash.ToLowerInvariant()
    Write-Host ("KillerPDF {0}: {1} ({2:N1} MB)" -f $version, $output, ((Get-Item -LiteralPath $output).Length / 1MB))
    Write-Host "SHA-256: $hash"
}

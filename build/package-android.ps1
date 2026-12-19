# package-android.ps1 - builds the signed Android app and checks its signature.
# release.ps1 calls it; run it alone to try the Android step without a release.
#
#   .\build\package-android.ps1 -Version 2.0.0 -OutputDir bin\Release\net10.0-windows\publish
#
# KILLER_ANDROID_KEY names the key file. The password comes from KILLER_ANDROID_KEY_PASS when that is
# set, and is asked for otherwise. It is handed to the build in this process's environment only and
# removed again afterwards; it is never printed or written to a file.
# The result is KillerPDF.apk. The name carries no version, so the landing page can link to
# releases/latest/download/KillerPDF.apk.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Version,
    [Parameter(Mandatory)][string]$OutputDir
)

$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent
$assetName = 'KillerPDF.apk'
# The certificate every Killer Tools Android app is signed with. Android installs an update only when
# the key matches, so a different certificate here means the wrong key and must never ship.
$expectedCertificate = '21aab3ebd2b6189d37802e2c8cf8c59004659d9600e865efed8d318ea1780116'

function Fail([string]$Message) { throw "Android package: $Message" }

$key = $env:KILLER_ANDROID_KEY
if (-not $key) { $key = [Environment]::GetEnvironmentVariable('KILLER_ANDROID_KEY', 'User') }
if (-not $key -or -not (Test-Path $key)) { Fail 'KILLER_ANDROID_KEY has to name the signing key file.' }

$buildTools = Join-Path $env:LOCALAPPDATA 'Android\Sdk\build-tools'
$apksigner = Get-ChildItem $buildTools -Filter apksigner.bat -Recurse -ErrorAction SilentlyContinue |
    Sort-Object { [version]$_.Directory.Name } -Descending | Select-Object -First 1 -ExpandProperty FullName
if (-not $apksigner) { Fail "apksigner was not found under $buildTools." }

$hadPassword = [bool]$env:KILLER_ANDROID_KEY_PASS
$hadKey = [bool]$env:KILLER_ANDROID_KEY
$project = Join-Path $repo 'Android\KillerPDF.Android.csproj'
$output = Join-Path $repo 'Android\bin\ForRelease'
try {
    $env:KILLER_ANDROID_KEY = $key
    if (-not $hadPassword) {
        $secure = Read-Host 'Android signing key password' -AsSecureString
        $env:KILLER_ANDROID_KEY_PASS = [System.Net.NetworkCredential]::new('', $secure).Password
        if (-not $env:KILLER_ANDROID_KEY_PASS) { Fail 'no password was given.' }
    }

    if (Test-Path $output) { Remove-Item $output -Recurse -Force }
    Write-Host 'Building the Android app'
    # From the Android folder, because its global.json picks the SDK that has the Android tools.
    Push-Location (Split-Path $project)
    try { dotnet build $project -c Release -p:ForRelease=true -nologo -v:q }
    finally { Pop-Location }
    if ($LASTEXITCODE -ne 0) { Fail 'the build failed. Its output is above.' }
} finally {
    if (-not $hadPassword) { Remove-Item Env:KILLER_ANDROID_KEY_PASS -ErrorAction SilentlyContinue }
    if (-not $hadKey) { Remove-Item Env:KILLER_ANDROID_KEY -ErrorAction SilentlyContinue }
}

$signed = Get-ChildItem $output -Filter 'net.killerpdf-Signed.apk' -Recurse | Select-Object -First 1 -ExpandProperty FullName
if (-not $signed) { Fail "no signed app was built under $output." }

$check = & $apksigner verify --print-certs $signed 2>&1 | Out-String
if ($LASTEXITCODE -ne 0) { Fail "apksigner does not accept the signature:`n$check" }
if ($check -notmatch 'certificate SHA-256 digest:\s*([0-9a-f]{64})') { Fail 'apksigner printed no certificate digest.' }
if ($Matches[1] -ne $expectedCertificate) { Fail "the app is signed with certificate $($Matches[1]), not the Killer Tools key." }

$badging = & (Join-Path (Split-Path $apksigner) 'aapt2.exe') dump badging $signed 2>&1 | Out-String
if ($badging -notmatch "package: name='net\.killerpdf' versionCode='\d+' versionName='$([regex]::Escape($Version))'") {
    Fail "the app is not net.killerpdf $Version."
}

New-Item -ItemType Directory -Force -Path $OutputDir | Out-Null
$target = Join-Path $OutputDir $assetName
Copy-Item $signed $target -Force
if ((Get-FileHash $signed).Hash -ne (Get-FileHash $target).Hash) { Fail 'the copied app does not match the built one.' }
Write-Host "Android app: $target ($('{0:N2} MB' -f ((Get-Item $target).Length / 1MB))), signed with the Killer Tools key"

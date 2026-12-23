# package-play.ps1 - builds the app bundle that Google Play takes, and checks it.
# It is the app from package-android.ps1 with the same ID. release.ps1 does not call this, and it changes nothing
# about the .apk.
#
#   .\build\package-play.ps1 -Version 2.0.2 -Upload 1 -OutputDir C:\Users\steve\scratch\kp-play-store\upload
#
# It builds a clean copy of the last commit, so changes that are not committed never get into the bundle.
# Google Play takes every version code once, even from a test, so -Upload goes up by one for each file sent there
# and starts at 1 again with a new version. Upload 1 of 2.0.2 has the version code 2000201.
#
# It needs no key and asks for none. The result, KillerPDF.aab, is unsigned, and Google Play takes it only
# after it is signed with the upload key.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Version,
    [Parameter(Mandatory)][ValidateRange(1, 99)][int]$Upload,
    [Parameter(Mandatory)][string]$OutputDir
)

$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent

# What differs between the Killer Tools apps. Everything below is the same for all of them.
$appId = 'net.killerpdf'
$assetName = 'KillerPDF.aab'
$projectFile = 'Android\KillerPDF.Android.csproj'
$leastTarget = 36         # Google Play takes new apps and updates from this API level on, since 2026-08-31
$leastPage = 16384        # and from 2027-02-01 on no update whose libraries need smaller memory pages

function Fail([string]$Message) { throw "Google Play bundle: $Message" }

$OutputDir = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputDir)
if ("$OutputDir\".StartsWith("$repo\", [StringComparison]::OrdinalIgnoreCase)) { Fail 'OutputDir has to be outside the repository.' }
$source = Join-Path $OutputDir "source-$assetName"
if (Test-Path $source) { Remove-Item $source -Recurse -Force }
New-Item -ItemType Directory -Force -Path $source | Out-Null
$commit = git -C $repo rev-parse --short HEAD
if ($LASTEXITCODE -ne 0) { Fail 'Git could not name the last commit.' }
git -C $repo archive --format=zip -o "$source.zip" $commit
if ($LASTEXITCODE -ne 0) { Fail 'Git could not copy the last commit.' }
Expand-Archive "$source.zip" $source
Remove-Item "$source.zip"
$left = @(git -C $repo status --porcelain).Count
Write-Host "Building the bundle for Google Play from commit $commit$(if ($left) { ", without $left uncommitted files" })"

$project = Join-Path $source $projectFile
$folder = Split-Path $project
$output = Join-Path $folder 'bin\ForPlay'
# Built from the Android folder so its global.json picks the SDK with the Android workload.
Push-Location $folder
try { dotnet build $project -c Release -p:ForPlay=true -p:PlayUpload=$Upload -nologo -v:q }
finally { Pop-Location }
if ($LASTEXITCODE -ne 0) { Fail 'the build failed. Its output is above.' }

# The build also leaves copies signed with a throwaway key, whose names end in -Signed. Google Play refuses those.
$bundle = Get-ChildItem $output -Filter "$appId.aab" -Recurse | Select-Object -First 1 -ExpandProperty FullName
if (-not $bundle) { Fail "no bundle was built under $output." }

$java = if ($env:JAVA_HOME) { Join-Path $env:JAVA_HOME 'bin\java.exe' } else { 'java' }
$bundletool = Get-ChildItem (Join-Path $env:ProgramFiles 'dotnet\packs\Microsoft.Android.Sdk.Windows') -Filter bundletool.jar -Recurse -ErrorAction SilentlyContinue |
    Sort-Object { [version]$_.Directory.Parent.Name } -Descending | Select-Object -First 1 -ExpandProperty FullName
if (-not $bundletool) { Fail 'bundletool.jar was not found in the Android workload.' }
$null = & $java -jar $bundletool validate --bundle $bundle
if ($LASTEXITCODE -ne 0) { Fail 'bundletool does not accept the bundle.' }
$dump = & $java -jar $bundletool dump manifest --bundle $bundle | Out-String
if ($LASTEXITCODE -ne 0) { Fail 'bundletool could not read the manifest.' }

# The manifest as it ships, with everything the libraries and the build added to it.
$android = 'http://schemas.android.com/apk/res/android'
$manifest = ([xml]$dump).manifest
$part = [version]$Version
$code = '{0}{1:00}{2:00}{3:00}' -f $part.Major, $part.Minor, $part.Build, $Upload
$found = '{0} {1} ({2})' -f $manifest.package, $manifest.GetAttribute('versionName', $android), $manifest.GetAttribute('versionCode', $android)
if ($found -ne "$appId $Version ($code)") { Fail "the bundle is $found, not $appId $Version ($code)." }
$target = [int]$manifest.'uses-sdk'.GetAttribute('targetSdkVersion', $android)
if ($target -lt $leastTarget) { Fail "it targets API level $target, and Google Play takes $leastTarget or newer." }
if ($manifest.application.GetAttribute('debuggable', $android) -eq 'true') { Fail 'it is debuggable.' }

# The answers given to Google Play cover the permissions in our own manifest, so nothing may add one unseen.
# A line with tools:node="remove" takes a library's permission out, so it is not one of ours.
$tools = 'http://schemas.android.com/tools'
function Get-Permission($From) { @($From.SelectNodes("*[starts-with(local-name(), 'uses-permission')]") | Where-Object { $_.GetAttribute('node', $tools) -ne 'remove' } | ForEach-Object { $_.GetAttribute('name', $android) } | Where-Object { $_ -notlike "$appId.*" } | Sort-Object) }
$ours = Get-Permission ([xml](Get-Content (Join-Path $folder 'AndroidManifest.xml') -Raw)).manifest
$shipped = Get-Permission $manifest
if (($ours -join ' ') -ne ($shipped -join ' ')) { Fail "its permissions are not those of AndroidManifest.xml.`nIn the bundle: $($shipped -join ', ')`nIn the manifest: $($ours -join ', ')" }

Add-Type -AssemblyName System.IO.Compression.FileSystem
$zip = [System.IO.Compression.ZipFile]::OpenRead($bundle)
try {
    if ($zip.Entries | Where-Object { $_.FullName -match '^META-INF/[^/]+\.(RSA|DSA|EC|SF)$' }) { Fail 'it is already signed.' }
    # It comes with the engine, the app has no use for it, and it reports its usage to Microsoft on its own.
    $onnx = @($zip.Entries | Where-Object { $_.FullName -match 'onnx' })
    if ($onnx -or $dump -match 'onnx') { Fail "ONNX Runtime is in it: $(($onnx | ForEach-Object FullName) -join ', ')" }
    $libraries = @($zip.Entries | Where-Object { $_.FullName -match '^base/lib/.+\.so$' })
    if (-not $libraries) { Fail 'it has no native libraries, so the check of their memory pages cannot be right.' }
    foreach ($library in $libraries) {
        $stream = $library.Open(); $memory = New-Object System.IO.MemoryStream
        try { $stream.CopyTo($memory) } finally { $stream.Dispose() }
        $bytes = $memory.ToArray()
        # Every library is a 64-bit ELF file. Its program headers name the page size each loaded part is made for.
        $at = [BitConverter]::ToInt64($bytes, 32); $size = [BitConverter]::ToUInt16($bytes, 54); $count = [BitConverter]::ToUInt16($bytes, 56)
        for ($i = 0; $i -lt $count; $i++) {
            $header = $at + $i * $size
            if ([BitConverter]::ToUInt32($bytes, $header) -eq 1 -and [BitConverter]::ToInt64($bytes, $header + 48) -lt $leastPage) { Fail "$($library.FullName) does not work with 16 KB memory pages." }
        }
    }
} finally { $zip.Dispose() }

$result =Join-Path $OutputDir $assetName
Copy-Item $bundle $result -Force
if ((Get-FileHash $bundle).Hash -ne (Get-FileHash $result).Hash) { Fail 'the copied bundle does not match the built one.' }
Remove-Item $source -Recurse -Force
Write-Host "Google Play bundle: $result ($('{0:N2} MB' -f ((Get-Item $result).Length / 1MB)))"
Write-Host "  $found from commit $commit, API level $target, $($libraries.Count) libraries ready for 16 KB pages"
Write-Host "  Permissions: $(($shipped | ForEach-Object { $_ -replace '^android\.permission\.' }) -join ', ')"
Write-Host '  Not signed. Sign it with the upload key before uploading it.'

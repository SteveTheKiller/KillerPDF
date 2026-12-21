#Requires -Version 5.1
<#
.SYNOPSIS
    KillerPDF release script: build payload, sign inner app, pack launcher, sign launcher, verify, and publish.
.DESCRIPTION
    1. Builds the ordinary multi-file KillerPDF.App payload without Costura/Fody weaving.
    2. Signs the first-party App EXE and App/Engine DLLs, regenerates their hash manifest, compresses that payload once,
       and embeds it in the public portable and installer executables.
    3. Signs both public executables. Prefers CertThumbprint (exact match) over CertName (CN match)
       and retries the timestamp across three TSA endpoints.
    4. Runs "signtool verify /pa /v" as a post-sign gate - aborts if either signature chain
       is not trusted to an accepted root.
    5. Builds the GPL source archive, the Linux .deb, .rpm, .tar.gz and AppImage, the Android app, checksums,
       and publish summary. The Linux packages need Python, and WSL with squashfs-tools, dpkg and binutils. They
       carry no Authenticode signature; SHA256SUMS.txt covers them. The Android app needs the Android SDK and the
       key file KILLER_ANDROID_KEY names, and asks for the key's password unless KILLER_ANDROID_KEY_PASS is set.

.PARAMETER CertThumbprint
    Preferred. SHA1 thumbprint of your code-signing certificate (40 hex chars, no spaces).
    Run: Get-ChildItem Cert:\CurrentUser\My | Select Thumbprint, Subject
    Omit if using CertName instead.

.PARAMETER CertName
    Fallback. CN (Subject) of your certificate as it appears in the Windows cert store.
    Ignored when CertThumbprint is supplied.

.PARAMETER SkipSign
    Skip signing for local test builds. Prints a red warning banner.

.PARAMETER ReuseDryRun
    Reuse a successful signed full dry run for the same source commit and exact artifacts.
    Implies PublishOnly. Keeps current audits, signatures, checksums and remote-state checks.

.PARAMETER SkipStoreSubmission
    Skip Store API preflight and submission. Still build, verify and upload the Store installer.

.EXAMPLE
    .\release.ps1 -CertThumbprint "AABBCC..."
.EXAMPLE
    .\release.ps1 -CertName "Open Source Developer, Stephen Riley"
.EXAMPLE
    .\release.ps1 -DryRun -SkipStoreSubmission
.EXAMPLE
    .\release.ps1 -ReuseDryRun -SkipStoreSubmission
#>
param(
    [string]$CertThumbprint = "",
    [string]$CertName       = "Open Source Developer Stephen Riley",
    [switch]$SkipSign,
    # Everything except tag push and GitHub release creation.
    [switch]$DryRun,
    # Skip build + sign and publish the artifacts already in the publish folder
    # (use after a completed normal run, so the signed exe is not rebuilt).
    [switch]$PublishOnly,
    [switch]$ReuseDryRun,
    [switch]$SkipStoreSubmission
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

if ($SkipSign -and -not $DryRun) {
    throw "-SkipSign is only allowed with -DryRun. Unsigned artifacts cannot be published."
}
if ($ReuseDryRun -and $SkipSign) { throw '-ReuseDryRun requires signed artifacts; do not combine it with -SkipSign.' }
if ($ReuseDryRun) { $PublishOnly = $true }

$proj         = Join-Path $PSScriptRoot "KillerPDF.csproj"
$publishDir   = Join-Path $PSScriptRoot "bin\Release\net10.0-windows\publish"
$portableExe   = Join-Path $publishDir "KillerPDF-Portable.exe"
$installerExe  = Join-Path $publishDir "KillerPDF.exe"
# The Microsoft Store installer carries its own .NET runtime; the Store downloads it through killerpdf.net/store.
$storeExe      = Join-Path $publishDir "KillerPDF-Store.exe"
$packageBuild  = Join-Path $PSScriptRoot "build\build-packages.ps1"
$portablePayloadDir  = Join-Path $PSScriptRoot "bin\Release\net10.0-windows\portable-package\payload"
$installerPayloadDir = Join-Path $PSScriptRoot "bin\Release\net10.0-windows\installer-package\payload"
. (Join-Path $PSScriptRoot 'build\payload-security.ps1')
. (Join-Path $PSScriptRoot 'build\release-validation.ps1')

# TSA endpoints - tried in order; first success wins.
$tsaList = @(
    "http://timestamp.digicert.com",
    "http://timestamp.sectigo.com",
    "http://ts.ssl.com"
)

# The package key that signs packages.killertools.net also signs SHA256SUMS.txt, which the Linux AppImage update checks
# (Linux/Kit/ReleaseSignature.cs). Its passphrase is the generic Credential Manager entry
# KillerTools.PackageSigningPassphrase and reaches WSL's gpg on stdin, never on a command line or in the environment.
# Both helpers are copied from killertools-apt\Add-Package.ps1.
$packageKey = '4E56189FB92F45E209477D2434EB09426BAF83A0'
function ConvertTo-WslPath([string]$Path) {
    $full = [IO.Path]::GetFullPath($Path)
    '/mnt/' + $full.Substring(0, 1).ToLowerInvariant() + $full.Substring(2).Replace('\', '/')
}
# A good signature from any key in WSL's keyring is not enough: gpg's VALIDSIG line ends with the signing key's primary
# fingerprint, and that has to be the package key's.
function Assert-PackageSignature([string]$Signature, [string]$Data, [string]$Key, [string]$Failure) {
    $status = & wsl.exe --exec gpg --batch --status-fd 1 --verify (ConvertTo-WslPath $Signature) (ConvertTo-WslPath $Data) 2> $null
    $verified = $LASTEXITCODE -eq 0
    $signer = @($status | Where-Object { $_ -match '^\[GNUPG:\] VALIDSIG ' } | ForEach-Object { ($_ -split ' ')[-1] })
    if (-not $verified -or $signer.Count -ne 1 -or $signer[0] -ne $Key) { throw $Failure }
}
if (-not ('KillerTools.PackageSecret' -as [type])) {
    Add-Type -Namespace KillerTools -Name PackageSecret -MemberDefinition @'
[System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential, CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
private struct CREDENTIAL
{
    public int Flags; public int Type; public System.IntPtr TargetName; public System.IntPtr Comment;
    public long LastWritten; public int CredentialBlobSize; public System.IntPtr CredentialBlob;
    public int Persist; public int AttributeCount; public System.IntPtr Attributes;
    public System.IntPtr TargetAlias; public System.IntPtr UserName;
}
[System.Runtime.InteropServices.DllImport("advapi32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)]
private static extern bool CredReadW(string target, int type, int flags, out System.IntPtr credential);
[System.Runtime.InteropServices.DllImport("advapi32.dll")]
private static extern void CredFree(System.IntPtr credential);
public static string Read(string target)
{
    System.IntPtr handle;
    if (!CredReadW(target, 1, 0, out handle)) return null;
    try
    {
        var credential = (CREDENTIAL)System.Runtime.InteropServices.Marshal.PtrToStructure(handle, typeof(CREDENTIAL));
        var bytes = new byte[credential.CredentialBlobSize];
        System.Runtime.InteropServices.Marshal.Copy(credential.CredentialBlob, bytes, 0, bytes.Length);
        return System.Text.Encoding.Unicode.GetString(bytes);
    }
    finally { CredFree(handle); }
}
'@
}

# Resolve the repo's default branch instead of hardcoding it, so the same script works across
# the Killer family. origin/HEAD is the best hint but it can go stale - it keeps naming a
# branch that was renamed away, which is exactly the state this repo was in - so a candidate
# is only accepted if it still exists on the remote. Order: origin/HEAD, then main, then master.
# Call it from inside the Push-Location block so git runs against this repo.
function Get-DefaultBranch {
    $remoteHeads = @(git ls-remote --heads origin 2>$null) |
        ForEach-Object { ($_ -split '\s+')[-1] -replace '^refs/heads/', '' }
    if (-not $remoteHeads) { return $null }

    $candidates = @()
    $originHead = git symbolic-ref --quiet refs/remotes/origin/HEAD 2>$null
    if ($originHead) { $candidates += (($originHead -replace '^refs/remotes/origin/', '').Trim()) }
    foreach ($c in @('main', 'master')) { if ($candidates -notcontains $c) { $candidates += $c } }

    foreach ($c in $candidates) {
        if ($c -and $remoteHeads -contains $c) { return $c }
    }
    return $null
}

function Assert-ReleaseReadme([string]$Text) {
    if ($Text -match 'Development\s+build') {
        throw 'README still contains Development build text.'
    }
    $sourceLink = 'https://github\.com/SteveTheKiller/KillerPDF/releases/download/v(?<sourceVersion>[0-9]+\.[0-9]+\.[0-9]+)/KillerPDF-\k<sourceVersion>-src\.zip'
    if ($Text -notmatch $sourceLink) {
        throw 'README is missing a versioned KillerPDF corresponding-source archive link.'
    }
}

function Assert-ReleaseStoreListing([string]$Text) {
    if ($Text -match 'PDFium') {
        throw 'The Store listing still contains a stale PDFium reference.'
    }
}

function Assert-ReleaseArtifactVersion([string]$Path, [string]$ExpectedVersion) {
    if (-not [IO.File]::Exists($Path)) { throw "Release artifact not found at: $Path" }
    $actualVersion = [Reflection.AssemblyName]::GetAssemblyName($Path).Version.ToString()
    if ($actualVersion -ne $ExpectedVersion) {
        throw "Release artifact $([IO.Path]::GetFileName($Path)) is version $actualVersion, expected $ExpectedVersion. Rebuild before publishing."
    }
}

function Test-ReleaseArtifacts(
    [string]$InstallerPath,
    [string]$PortablePath,
    [string]$StorePath,
    [string]$ExpectedVersion,
    [bool]$RequireValidSignature,
    [bool]$SkipStartupChecks = $false
) {
    Write-Host "`n==> Testing final release artifacts..." -ForegroundColor Cyan
    foreach ($artifact in @($InstallerPath, $PortablePath, $StorePath)) {
        Assert-ReleaseArtifactVersion $artifact $ExpectedVersion
        if ($RequireValidSignature) {
            $signature = Get-AuthenticodeSignature -LiteralPath $artifact
            if ($signature.Status -ne [System.Management.Automation.SignatureStatus]::Valid) {
                throw "Authenticode validation failed for $artifact with status $($signature.Status)."
            }
            Assert-EmbeddedFirstPartySignatures $artifact
        }
    }

    if ($SkipStartupChecks) {
        Write-Host '    Startup/installer checks reused from the matching signed dry run.' -ForegroundColor Green
        return
    }
    & (Join-Path $PSScriptRoot 'build\Test-GuiStartup.ps1') -ExePath $PortablePath

    $installRoot = Join-Path $env:TEMP ('KillerPDF-release-install-' + [Guid]::NewGuid().ToString('N'))
    $previousTestRoot = [Environment]::GetEnvironmentVariable('KILLERPDF_TEST_INSTALL_ROOT')
    $previousSkipRegistration = [Environment]::GetEnvironmentVariable('KILLERPDF_SKIP_REGISTRATION')
    try {
        [Environment]::SetEnvironmentVariable('KILLERPDF_TEST_INSTALL_ROOT', $installRoot)
        [Environment]::SetEnvironmentVariable('KILLERPDF_SKIP_REGISTRATION', '1')
        $installProcess = Start-Process -FilePath $InstallerPath -ArgumentList '/install-user' -Wait -PassThru
        if ($installProcess.ExitCode -ne 0) {
            throw "Signed installer smoke test failed with exit code $($installProcess.ExitCode)."
        }

        $installedExe = Join-Path $installRoot 'KillerPDF.App.exe'
        $installedAssembly = Join-Path $installRoot 'KillerPDF.App.dll'
        Assert-ReleaseArtifactVersion $installedAssembly $ExpectedVersion
        if (-not [IO.File]::Exists($installedExe)) {
            throw "Signed installer smoke test did not install KillerPDF.App.exe."
        }
        if ($RequireValidSignature) { Assert-FirstPartyPayloadSignatures $installRoot }
        & (Join-Path $PSScriptRoot 'build\Test-GuiStartup.ps1') -ExePath $installedExe
    }
    finally {
        [Environment]::SetEnvironmentVariable('KILLERPDF_TEST_INSTALL_ROOT', $previousTestRoot)
        [Environment]::SetEnvironmentVariable('KILLERPDF_SKIP_REGISTRATION', $previousSkipRegistration)
        if ([IO.Directory]::Exists($installRoot)) { [IO.Directory]::Delete($installRoot, $true) }
    }
    Write-Host "    Installer, installed app, and portable startup checks passed." -ForegroundColor Green
}

Write-Host "`n==> Release metadata preflight..." -ForegroundColor Cyan
Assert-ReleaseReadme ([IO.File]::ReadAllText((Join-Path $PSScriptRoot 'README.md')))
Assert-ReleaseStoreListing ([IO.File]::ReadAllText((Join-Path $PSScriptRoot 'store\KillerPDF-Store-listing.csv')))
$csprojRaw = Get-Content -Path $proj -Raw
if ($csprojRaw -notmatch '<Version>([0-9]+\.[0-9]+\.[0-9]+)</Version>') {
    throw "No <Version>x.y.z</Version> found in KillerPDF.csproj"
}
$Version = $Matches[1]
$Tag = "v$Version"
$engineProject = Join-Path $PSScriptRoot 'engine\KillerPdf.Engine\KillerPdf.Engine.csproj'
[xml]$engineMetadata = Get-Content -LiteralPath $engineProject -Raw
$engineVersion = [string]$engineMetadata.Project.PropertyGroup.Version
if ($engineVersion -ne $Version) {
    throw "Engine version $engineVersion does not match app version $Version. Update both before releasing."
}
$changelog = Get-Content -Path (Join-Path $PSScriptRoot 'CHANGELOG.md') -Raw
if ($changelog -match ('(?im)^## \[' + [regex]::Escape($Version) + '\] - UNRELEASED\s*$')) {
    throw "CHANGELOG.md section [$Version] is still marked Unreleased"
}
if ($changelog -notmatch [regex]::Escape("## [$Version]")) {
    throw "CHANGELOG.md has no [$Version] section"
}

# The About card shows <ReleaseDate> beside the version so users can tell how old
# their build is. It is a hand-edited csproj field, so it silently goes stale unless
# something checks it - that something is here. It must equal the date on this
# version's CHANGELOG section, which is the date the release actually goes out.
if ($csprojRaw -notmatch '<ReleaseDate>([0-9]{4}-[0-9]{2}-[0-9]{2})</ReleaseDate>') {
    throw "No <ReleaseDate>yyyy-MM-dd</ReleaseDate> found in KillerPDF.csproj"
}
$releaseDate = $Matches[1]
if ($changelog -notmatch ('## \[' + [regex]::Escape($Version) + '\] - ([0-9]{4}-[0-9]{2}-[0-9]{2})')) {
    throw "CHANGELOG.md section [$Version] has no yyyy-MM-dd date"
}
$changelogDate = $Matches[1]
if ($releaseDate -ne $changelogDate) {
    throw "csproj <ReleaseDate> is $releaseDate but CHANGELOG [$Version] is dated $changelogDate. Bump the csproj."
}
Write-Host "    Release date: $releaseDate"

Write-Host "`n==> Auditing package vulnerabilities..." -ForegroundColor Cyan
# The app audit does not surface the engine's own package references, and the NuGet engine
# workflow fails on any engine advisory after the release is already published, so audit both.
# The Linux app has packages of its own.
$linuxProject = Join-Path $PSScriptRoot 'Linux\KillerPDF.Linux.csproj'
foreach ($auditProject in @($proj, $engineProject, $linuxProject)) {
    $auditOutput = @(dotnet list $auditProject package --vulnerable --include-transitive 2>&1)
    $auditExitCode = $LASTEXITCODE
    $auditText = ($auditOutput | Out-String).TrimEnd()
    if ($auditText) { Write-Host $auditText }
    if ($auditExitCode -ne 0) { throw "Package vulnerability audit failed to run for $auditProject." }
    if ($auditText -match '(?i)has the following vulnerable packages') {
        throw "Vulnerable packages were found in $auditProject. Update them before releasing."
    }
}

Write-Host "`n==> Git preflight..." -ForegroundColor Cyan
Push-Location $PSScriptRoot
try {
    $defaultBranch = Get-DefaultBranch
    if (-not $defaultBranch) { throw "Could not determine the default branch from origin" }
    $branch = git rev-parse --abbrev-ref HEAD
    if ($LASTEXITCODE -ne 0) { throw "Could not read the current branch" }
    if ($branch.Trim() -ne $defaultBranch) { throw "On branch '$branch', expected $defaultBranch" }
    $dirty = git status --porcelain
    if ($LASTEXITCODE -ne 0) { throw "Could not read the working tree status" }
    if ($dirty) { throw "Working tree is not clean. Commit your changes first:`n$($dirty -join "`n")" }
    git fetch origin $defaultBranch --quiet
    if ($LASTEXITCODE -ne 0) { throw "Could not fetch origin/$defaultBranch; cannot verify release source" }
    $localHead = git rev-parse HEAD
    if ($LASTEXITCODE -ne 0) { throw "Could not read the local commit" }
    $remoteHead = git rev-parse "refs/remotes/origin/$defaultBranch"
    if ($LASTEXITCODE -ne 0) { throw "Could not read origin/$defaultBranch" }
    if ($localHead.Trim() -ne $remoteHead.Trim()) {
        if ($DryRun) { Write-Warning "Local $defaultBranch and origin/$defaultBranch differ. A real release requires pushing or pulling first." }
        else { throw "Local $defaultBranch and origin/$defaultBranch differ. Push or pull first." }
    }
} finally {
    Pop-Location
}

$releaseValidationHead = $localHead.Trim()
$validationDirectory = Join-Path $publishDir 'release-validation'
$engineTrxPath = Join-Path $validationDirectory 'engine.trx'
$desktopTrxPath = Join-Path $validationDirectory 'desktop.trx'
if ($ReuseDryRun) {
    $null = Read-ReleaseDryRun -PublishDirectory $publishDir -Version $Version -SourceCommit $releaseValidationHead
    Write-Host '    Reusing successful dry-run tests for these exact source and artifact bytes.' -ForegroundColor Green
} else {
    # Invalidate earlier success before any new run can rebuild artifacts or rerun tests.
    Reset-ReleaseDryRun -PublishDirectory $publishDir
}

# release.ps1 runs no tests. test.ps1 runs the engine and desktop unit tests and stamps its results
# with the commit and version; a release only takes results from this exact commit.
$testResultsDirectory = Join-Path $PSScriptRoot 'test-results'
if (-not $ReuseDryRun) {
    $testSourcePath = Join-Path $testResultsDirectory 'source.json'
    if (-not (Test-Path -LiteralPath $testSourcePath)) { throw 'No test results found. Run .\test.ps1 first.' }
    $tested = Get-Content -Raw -LiteralPath $testSourcePath | ConvertFrom-Json
    if ($tested.Dirty) { throw 'test.ps1 ran with uncommitted changes. Commit, then run .\test.ps1 again.' }
    if ($tested.Commit -ne $releaseValidationHead) { throw "test.ps1 ran on $($tested.Commit), but HEAD is $releaseValidationHead. Run .\test.ps1 again." }
    if ($tested.Version -ne "$Version.0") { throw "test.ps1 ran on version $($tested.Version), but this release is $Version.0. Run .\test.ps1 again." }
    Assert-ReleaseTestResult (Join-Path $testResultsDirectory 'engine.trx') 'KillerPdf.Engine.Tests.dll'
    Assert-ReleaseTestResult (Join-Path $testResultsDirectory 'desktop.trx') 'KillerPDF.Tests.dll'
    Write-Host "    Using test.ps1 results for $($releaseValidationHead.Substring(0, 7)), finished $($tested.Finished)" -ForegroundColor Green
}

# Nothing outside this checkout changes until every check has passed: the WinGet fork sync and
# every push happen in the publish phase at the end (BF-A009).

# The Linux packages go out from the same folder as the Windows ones.
# Their names carry no version, so links to releases/latest/download/<name> never go stale.
$linuxDeb      = Join-Path $publishDir 'KillerPDF-linux-amd64.deb'
$linuxRpm      = Join-Path $publishDir 'KillerPDF-linux-x86_64.rpm'
$linuxTgz      = Join-Path $publishDir 'KillerPDF-linux-x86_64.tar.gz'
$linuxAppImage = Join-Path $publishDir 'KillerPDF-x86_64.AppImage'
$androidApk    = Join-Path $publishDir 'KillerPDF.apk'

if (-not $PublishOnly) {

# 0. Linux packaging preflight, before anything is built or signed
Write-Host "`n==> Checking the Linux packaging tools..." -ForegroundColor Cyan
if (-not (Get-Command python -ErrorAction SilentlyContinue)) { throw 'The Linux build needs Python, and python is not on the PATH.' }
& python --version
if ($LASTEXITCODE -ne 0) { throw 'The Linux build needs Python, and python does not run.' }
if (-not (Get-Command wsl.exe -ErrorAction SilentlyContinue)) { throw 'The Linux packages need WSL, which is not installed.' }
foreach ($tool in @(
    @{ Name = 'mksquashfs'; Package = 'squashfs-tools' },
    @{ Name = 'dpkg-deb'; Package = 'dpkg' },
    @{ Name = 'objdump'; Package = 'binutils' }
)) {
    & wsl.exe --exec which $tool.Name
    if ($LASTEXITCODE -ne 0) { throw "WSL did not find $($tool.Name). The Linux packages need the $($tool.Package) package there." }
}
$androidKey = if ($env:KILLER_ANDROID_KEY) { $env:KILLER_ANDROID_KEY } else { [Environment]::GetEnvironmentVariable('KILLER_ANDROID_KEY', 'User') }
if (-not $androidKey -or -not (Test-Path $androidKey)) { throw 'KILLER_ANDROID_KEY has to name the Android signing key file.' }
# The package repository is published after the release is public, so its login and signing key are
# checked here, where -DryRun sees them, instead of failing after the tag.
try { & (Join-Path (Split-Path $PSScriptRoot -Parent) 'killertools-apt\Test-PublishReady.ps1') }
catch { throw "packages.killertools.net could not be published: $($_.Exception.Message)" }

# 0. SimplySign preflight
if (-not $SkipSign) {
    $ssProc = Get-Process -Name "SimplySignDesktop" -ErrorAction SilentlyContinue
    if (-not $ssProc) {
        Write-Host ""
        Write-Warning "SimplySign Desktop does not appear to be running."
        Write-Host    "    Start it and wait for it to show 'Connected', then press Enter to continue."
        Write-Host    "    Or press Ctrl+C to abort."
        $null = Read-Host
    } else {
        Write-Host "`n==> SimplySign Desktop is running (PID $($ssProc.Id))." -ForegroundColor Green
    }
}

# 0. Translation parity
# Every localization must carry the complete English key set, and the placeholders have to match:
# a translation loads perfectly and still throws at runtime when string.Format is handed a value
# the translation dropped or renumbered. Ported from KillerNotes, which took it from Killendar.
#
# First, because it is a pure source check and costs nothing. Without it this tree silently drifted
# to ten locales missing the same 20 keys - the whole crash dialog among them - and a pl-PL key that
# does not exist in English. Nothing reported it until users did.
Write-Host "`n==> Checking translations..." -ForegroundColor Cyan

function Read-StringMap([string]$Path) {
    [xml]$document = Get-Content -Path $Path -Raw
    $map = @{}
    foreach ($node in $document.ResourceDictionary.ChildNodes) {
        if ($node.NodeType -ne [System.Xml.XmlNodeType]::Element) { continue }
        $key = $node.GetAttribute('Key', 'http://schemas.microsoft.com/winfx/2006/xaml')
        if ($key) { $map[$key] = [string]$node.InnerText }
    }
    return $map
}

$stringsDir = Join-Path $PSScriptRoot 'Strings'
$englishStrings = Read-StringMap (Join-Path $stringsDir 'en-US.xaml')
if ($englishStrings.Count -eq 0) { throw "English translation file contains no resource keys." }
foreach ($localeFile in Get-ChildItem $stringsDir -Filter '*.xaml') {
    if ($localeFile.Name -eq 'en-US.xaml') { continue }
    $localized = Read-StringMap $localeFile.FullName
    $missing = @($englishStrings.Keys | Where-Object { -not $localized.ContainsKey($_) })
    $extra   = @($localized.Keys | Where-Object { -not $englishStrings.ContainsKey($_) })
    $empty   = @($localized.Keys | Where-Object { [string]::IsNullOrWhiteSpace($localized[$_]) })
    $placeholderMismatch = @()
    foreach ($key in $englishStrings.Keys) {
        if (-not $localized.ContainsKey($key)) { continue }
        $englishPlaceholders = @([regex]::Matches($englishStrings[$key], '\{\d+(?::[^}]*)?\}') |
            ForEach-Object Value | Sort-Object)
        $localizedPlaceholders = @([regex]::Matches($localized[$key], '\{\d+(?::[^}]*)?\}') |
            ForEach-Object Value | Sort-Object)
        if ([string]::Join('|', $englishPlaceholders) -ne
            [string]::Join('|', $localizedPlaceholders)) {
            $placeholderMismatch += $key
        }
    }
    if ($missing.Count -or $extra.Count -or $empty.Count -or $placeholderMismatch.Count) {
        if ($missing.Count)             { Write-Host "    missing: $($missing -join ', ')" -ForegroundColor Yellow }
        if ($extra.Count)               { Write-Host "    extra:   $($extra -join ', ')" -ForegroundColor Yellow }
        if ($empty.Count)               { Write-Host "    empty:   $($empty -join ', ')" -ForegroundColor Yellow }
        if ($placeholderMismatch.Count) { Write-Host "    placeholders: $($placeholderMismatch -join ', ')" -ForegroundColor Yellow }
        throw "$($localeFile.Name) is incomplete: missing=$($missing.Count), extra=$($extra.Count), empty=$($empty.Count), placeholder mismatches=$($placeholderMismatch.Count)"
    }
}
Write-Host "    Translations OK: $($englishStrings.Count) keys across $((Get-ChildItem $stringsDir -Filter '*.xaml').Count) languages" -ForegroundColor Green

Write-Host "`n==> Checking landing page translations..." -ForegroundColor Cyan
$landingDir = Join-Path $PSScriptRoot 'pdf-landing'
$siteI18nRaw = Get-Content -Path (Join-Path $landingDir 'kp-i18n.js') -Raw
$siteI18nMatch = [regex]::Match($siteI18nRaw, '(?s)^var I18N = (?<json>\{.*?\n\});')
if (-not $siteI18nMatch.Success) { throw "Could not read the landing page translation dictionary." }
$siteI18n = $siteI18nMatch.Groups['json'].Value | ConvertFrom-Json
foreach ($patch in [regex]::Matches($siteI18nRaw, '(?s)Object\.assign\(I18N\["(?<loc>[^"]+)"\],\s*\{(?<body>.*?)\}\);')) {
    $target = $siteI18n.PSObject.Properties[$patch.Groups['loc'].Value]
    if (-not $target) { continue }
    foreach ($pair in [regex]::Matches($patch.Groups['body'].Value, '(?:"(?<k>[^"]+)"|(?<k>[A-Za-z_][A-Za-z0-9_]*))\s*:\s*"(?<v>(?:[^"\\]|\\.)*)"')) {
        $target.Value | Add-Member -NotePropertyName $pair.Groups['k'].Value -NotePropertyValue $pair.Groups['v'].Value -Force
    }
}
# Side files such as kp-i18n-downloads.js add their keys to every language at load time, as one key list and
# one list of texts per language, so the check counts them as the page does.
foreach ($sideFile in Get-ChildItem $landingDir -Filter 'kp-i18n-*.js') {
    $sideRaw = Get-Content -Path $sideFile.FullName -Raw
    $sideKeys = [regex]::Match($sideRaw, '(?s)var keys = (?<json>\[.*?\]);')
    $sideTexts = [regex]::Match($sideRaw, '(?s)var texts = (?<json>\{.*?\n  \});')
    if (-not $sideKeys.Success) { continue }
    if (-not $sideTexts.Success) { throw "$($sideFile.Name) has a key list but no texts the release can read." }
    # Windows PowerShell hands a JSON array down the pipeline as one item, so it is assigned before it is wrapped.
    $keyList = $sideKeys.Groups['json'].Value | ConvertFrom-Json
    $keyList = @($keyList)
    foreach ($entry in ($sideTexts.Groups['json'].Value | ConvertFrom-Json).PSObject.Properties) {
        $target = $siteI18n.PSObject.Properties[$entry.Name]
        if (-not $target) { continue }
        $values = @($entry.Value)
        if ($values.Count -ne $keyList.Count) { throw "$($sideFile.Name) has $($values.Count) texts for $($entry.Name), expected $($keyList.Count)." }
        for ($i = 0; $i -lt $keyList.Count; $i++) {
            $target.Value | Add-Member -NotePropertyName $keyList[$i] -NotePropertyValue $values[$i] -Force
        }
    }
}
$siteLocales = @($siteI18n.PSObject.Properties)
if ($siteLocales.Count -eq 0) { throw "Landing page translation dictionary contains no locales." }
$requiredSiteKeys = New-Object 'System.Collections.Generic.HashSet[string]'
foreach ($htmlFile in Get-ChildItem $landingDir -Filter '*.html') {
    $html = Get-Content -Path $htmlFile.FullName -Raw
    foreach ($match in [regex]::Matches($html, 'data-i18n="([^"]+)"')) { [void]$requiredSiteKeys.Add($match.Groups[1].Value) }
    foreach ($match in [regex]::Matches($html, '\bui_Key_[A-Za-z0-9_]+\b')) { [void]$requiredSiteKeys.Add($match.Value) }
}
foreach ($jsFile in Get-ChildItem $landingDir -Filter '*.js') {
    $javascript = Get-Content -Path $jsFile.FullName -Raw
    foreach ($match in [regex]::Matches($javascript, '\bui_Key_[A-Za-z0-9_]+\b')) { [void]$requiredSiteKeys.Add($match.Value) }
}
foreach ($locale in $siteLocales) {
    $localizedKeys = @($locale.Value.PSObject.Properties.Name)
    $missing = @($requiredSiteKeys | Where-Object { $_ -notin $localizedKeys } | Sort-Object)
    $empty = @($locale.Value.PSObject.Properties | Where-Object { $_.Name -in $requiredSiteKeys -and [string]::IsNullOrWhiteSpace([string]$_.Value) } | ForEach-Object Name | Sort-Object)
    if ($missing.Count -or $empty.Count) {
        if ($missing.Count) { Write-Host "    missing: $($missing -join ', ')" -ForegroundColor Yellow }
        if ($empty.Count)   { Write-Host "    empty:   $($empty -join ', ')" -ForegroundColor Yellow }
        throw "Landing page locale $($locale.Name) is incomplete: missing=$($missing.Count), empty=$($empty.Count)"
    }
}
Write-Host "    Landing translations OK: $($requiredSiteKeys.Count) used keys across $($siteLocales.Count) locales" -ForegroundColor Green

# 1. Build the portable and installed packages
Write-Host "`n==> Building portable and installer packages..." -ForegroundColor Cyan
$packageBuildArguments = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', $packageBuild)
if (-not $SkipSign) { $packageBuildArguments += '-RequireSignature' }
& powershell @packageBuildArguments
if ($LASTEXITCODE -ne 0) { throw "Package build failed." }
$innerFiles = @(
    Get-FirstPartyPayloadFiles $portablePayloadDir
    Get-FirstPartyPayloadFiles $installerPayloadDir
)
foreach ($artifact in @($portableExe, $installerExe) + $innerFiles) {
    if (-not (Test-Path $artifact)) { throw "Release artifact not found at: $artifact" }
}
Write-Host "    Portable : $portableExe" -ForegroundColor Green
Write-Host "    Installer: $installerExe" -ForegroundColor Green

# 3. Sign
if (-not $SkipSign) {
    Write-Host "`n==> Locating signtool..." -ForegroundColor Cyan
    $signtool = $null
    $kitBase  = "${env:ProgramFiles(x86)}\Windows Kits\10\bin"
    if (Test-Path $kitBase) {
        $signtool = Get-ChildItem "$kitBase\*\x64\signtool.exe" -Recurse -ErrorAction SilentlyContinue |
                    Sort-Object FullName -Descending | Select-Object -First 1 -ExpandProperty FullName
    }
    if (-not $signtool) { throw "signtool.exe not found. Install the Windows SDK." }
    Write-Host "    $signtool"

    # Build cert selector args
    $certArgs = if ($CertThumbprint) {
        Write-Host "`n==> Signing with thumbprint $CertThumbprint..." -ForegroundColor Cyan
        @("/sha1", $CertThumbprint)
    } else {
        Write-Host "`n==> Signing with CN: $CertName..." -ForegroundColor Cyan
        @("/n", $CertName)
    }

    # Sign the real installed application before it is compressed into the public launcher.
    # Third-party binaries retain their publishers' signatures; only Killer-owned binaries are signed here.
    Write-Host "`n==> Signing inner applications before payload packaging..." -ForegroundColor Cyan
    foreach ($innerExe in $innerFiles) {
        $innerSigned = $false
        foreach ($tsa in $tsaList) {
            & $signtool sign /fd sha256 /tr $tsa /td sha256 @certArgs `
                /d "KillerPDF Application" /du "https://killerpdf.net" /v $innerExe
            if ($LASTEXITCODE -eq 0) { $innerSigned = $true; break }
            Start-Sleep -Seconds 3
        }
        if (-not $innerSigned) { throw "Signing the inner application failed on all TSA endpoints: $innerExe" }
        & $signtool verify /pa /v $innerExe
        if ($LASTEXITCODE -ne 0) { throw "Inner application signature verification failed: $innerExe" }
    }

    # Signing changes EXE and DLL hashes. Rebuild the manifest, compressed payload, and outer
    # launcher so the payload contains the signed bytes and verifies them after extraction.
    Write-Host "`n==> Repacking signed payload..." -ForegroundColor Cyan
    & powershell -NoProfile -ExecutionPolicy Bypass -File $packageBuild -RepackOnly -RequireSignature
    if ($LASTEXITCODE -ne 0) { throw "Signed payload repack failed." }

    # Timestamp both public artifacts with retry across TSA list.
    foreach ($publicExe in @($portableExe, $installerExe)) {
        $signed = $false
        foreach ($tsa in $tsaList) {
            Write-Host "    Trying TSA for $([IO.Path]::GetFileName($publicExe)): $tsa"
            & $signtool sign /fd sha256 /tr $tsa /td sha256 @certArgs `
                /d "KillerPDF" /du "https://killerpdf.net" /v $publicExe
            if ($LASTEXITCODE -eq 0) { $signed = $true; break }
            Start-Sleep -Seconds 3
        }
        if (-not $signed) { throw "Signing failed on all TSA endpoints: $publicExe" }
    }

    # Post-sign verification gate
    Write-Host "`n==> Verifying signature chain (/pa)..." -ForegroundColor Cyan
    foreach ($publicExe in @($portableExe, $installerExe)) {
        & $signtool verify /pa /v $publicExe
        if ($LASTEXITCODE -ne 0) {
            throw "signtool verify FAILED for $publicExe. DO NOT RELEASE."
        }
    }
    Write-Host "    Signature chain OK." -ForegroundColor Green

    # Print the thumbprint of the cert that was actually used
    try {
        $cert = [System.Security.Cryptography.X509Certificates.X509Certificate]::CreateFromSignedFile($installerExe)
        $cert2 = [System.Security.Cryptography.X509Certificates.X509Certificate2]::new($cert)
        $actualThumb = $cert2.Thumbprint
        $actualCN    = $cert2.GetNameInfo(
            [System.Security.Cryptography.X509Certificates.X509NameType]::SimpleName, $false)
        Write-Host "    Signer : $actualCN" -ForegroundColor Green
        Write-Host "    Thumbprint: $actualThumb" -ForegroundColor Green
    } catch {
        Write-Warning "    Could not read signer info from signed EXE: $_"
        $actualThumb = "(unknown)"
        $actualCN    = "(unknown)"
    }
} else {
    Write-Host ""
    Write-Host "  #####################################################" -ForegroundColor Red
    Write-Host "  ##  WARNING: -SkipSign is set. EXE IS NOT SIGNED.  ##" -ForegroundColor Red
    Write-Host "  ##  DO NOT DISTRIBUTE this build as a release.     ##" -ForegroundColor Red
    Write-Host "  #####################################################" -ForegroundColor Red
    $actualThumb = "(not signed)"
    $actualCN    = "(not signed)"
}

# The payload build deliberately suppresses the app project's AfterPublish source target.
# Generate the GPL source artifact once, beside the final public launcher.
$projectXml = [xml](Get-Content -Raw -LiteralPath $proj)
$releaseVersionNode = $projectXml.SelectSingleNode('/Project/PropertyGroup/Version')
if (-not $releaseVersionNode) { throw "Version missing from KillerPDF.csproj." }
$sourceBundleScript = Join-Path $PSScriptRoot 'build\bundle-source.ps1'
$releaseBuildVersion = $releaseVersionNode.InnerText
& powershell -NoProfile -ExecutionPolicy Bypass -File $sourceBundleScript `
    -ProjectDir $PSScriptRoot -Version $releaseBuildVersion -AppName 'KillerPDF' -PublishDir $publishDir
if ($LASTEXITCODE -ne 0) { throw "Source bundle failed." }

# 3b. Microsoft Store installer
Write-Host "`n==> Building the Microsoft Store installer..." -ForegroundColor Cyan
$storeBuildArguments = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', (Join-Path $PSScriptRoot 'build\build-store.ps1'))
if ($SkipSign) { $storeBuildArguments += '-SkipSign' }
elseif ($CertThumbprint) { $storeBuildArguments += @('-CertThumbprint', $CertThumbprint) }
else { $storeBuildArguments += @('-CertName', $CertName) }
& powershell @storeBuildArguments
if ($LASTEXITCODE -ne 0) { throw "Microsoft Store installer build failed." }
Assert-ReleaseArtifactVersion $storeExe "$releaseBuildVersion.0"

# 3c. Linux packages. Both hold the same files, built from scratch in one work folder.
Write-Host "`n==> Building the Linux packages..." -ForegroundColor Cyan
$linuxWork = Join-Path $PSScriptRoot 'bin\Release\linux-x64\package'
if ([IO.Directory]::Exists($linuxWork)) { [IO.Directory]::Delete($linuxWork, $true) }
# build-deb.ps1 makes the .rpm and .tar.gz from its .deb, so an older pair must not stand in either.
foreach ($stale in @($linuxRpm, $linuxTgz)) { if ([IO.File]::Exists($stale)) { [IO.File]::Delete($stale) } }
foreach ($package in @(
    @{ Script = 'build\build-deb.ps1'; Path = $linuxDeb },
    @{ Script = 'build\build-appimage.ps1'; Path = $linuxAppImage }
)) {
    # An older package must not stand in for one this run did not make.
    if ([IO.File]::Exists($package.Path)) { [IO.File]::Delete($package.Path) }
    & powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot $package.Script) -OutputDir $publishDir -WorkDir $linuxWork
    if ($LASTEXITCODE -ne 0) { throw "Linux package build failed: $($package.Script)" }
    if (-not [IO.File]::Exists($package.Path)) { throw "The Linux build did not produce $($package.Path)." }
    # Windows PowerShell cannot load the name of an assembly compiled for Linux, so this reads the file version.
    $linuxVersion = [Diagnostics.FileVersionInfo]::GetVersionInfo((Join-Path $linuxWork 'AppDir\usr\lib\killerpdf\KillerPDF.dll')).FileVersion
    if ($linuxVersion -ne "$releaseBuildVersion.0") { throw "$($package.Script) packed version $linuxVersion, expected $releaseBuildVersion.0." }
}
foreach ($made in @($linuxRpm, $linuxTgz)) {
    if (-not [IO.File]::Exists($made)) { throw "The Linux build did not produce $made." }
}

# 3d. Android app, signed with the Killer Tools Android key
Write-Host "`n==> Building the Android app..." -ForegroundColor Cyan
if ([IO.File]::Exists($androidApk)) { [IO.File]::Delete($androidApk) }
& (Join-Path $PSScriptRoot 'build\package-android.ps1') -Version $releaseBuildVersion -OutputDir $publishDir
if (-not [IO.File]::Exists($androidApk)) { throw "The Android build did not produce $androidApk." }

} else {
    # PublishOnly: the artifacts from the last full run are the release.
    Write-Host "`n==> PublishOnly: skipping build and sign, using existing artifacts." -ForegroundColor Yellow
    $expectedAssemblyVersion = "$Version.0"
    foreach ($artifact in @($portableExe, $installerExe, $storeExe)) {
        Assert-ReleaseArtifactVersion $artifact $expectedAssemblyVersion
    }
    # The Linux and Android packages have no version Windows can read. SHA256SUMS.txt below ties them to the run that built them.
    foreach ($package in @($linuxDeb, $linuxRpm, $linuxTgz, $linuxAppImage, $androidApk)) {
        if (-not [IO.File]::Exists($package)) { throw "Release artifact not found at: $package" }
    }
    # Without that file, nothing shows the AppImage, whose name has no version, came from this release and not an older run.
    if (-not $ReuseDryRun -and -not [IO.File]::Exists((Join-Path $publishDir 'SHA256SUMS.txt'))) {
        throw "PublishOnly needs the SHA256SUMS.txt from the full run that built these artifacts. Run a full release build first."
    }
    if (-not $ReuseDryRun -and -not [IO.File]::Exists((Join-Path $publishDir 'SHA256SUMS.txt.sig'))) {
        throw "PublishOnly needs the SHA256SUMS.txt.sig from the full run that built these artifacts. Run a full release build first."
    }
    $actualThumb = "(existing signature)"
    $actualCN    = "(existing signature)"
}

# 4. SHA256 (final EXEs)
$expectedAssemblyVersion = "$Version.0"
Test-ReleaseArtifacts -InstallerPath $installerExe -PortablePath $portableExe -StorePath $storeExe `
    -ExpectedVersion $expectedAssemblyVersion -RequireValidSignature (-not $SkipSign) -SkipStartupChecks ([bool]$ReuseDryRun)

Write-Host "`n==> Computing final SHA256 values..." -ForegroundColor Cyan
$portableHash  = (Get-FileHash $portableExe -Algorithm SHA256).Hash
$installerHash = (Get-FileHash $installerExe -Algorithm SHA256).Hash
$storeHash     = (Get-FileHash $storeExe -Algorithm SHA256).Hash
$debHash       = (Get-FileHash $linuxDeb -Algorithm SHA256).Hash
$rpmHash       = (Get-FileHash $linuxRpm -Algorithm SHA256).Hash
$tgzHash       = (Get-FileHash $linuxTgz -Algorithm SHA256).Hash
$appImageHash  = (Get-FileHash $linuxAppImage -Algorithm SHA256).Hash
$apkHash       = (Get-FileHash $androidApk -Algorithm SHA256).Hash
Write-Host "    KillerPDF-Portable.exe : $portableHash" -ForegroundColor Green
Write-Host "    KillerPDF.exe          : $installerHash" -ForegroundColor Green
Write-Host "    KillerPDF-Store.exe    : $storeHash" -ForegroundColor Green
Write-Host "    Linux .deb             : $debHash" -ForegroundColor Green
Write-Host "    Linux .rpm             : $rpmHash" -ForegroundColor Green
Write-Host "    Linux .tar.gz          : $tgzHash" -ForegroundColor Green
Write-Host "    Linux AppImage         : $appImageHash" -ForegroundColor Green
Write-Host "    KillerPDF.apk          : $apkHash" -ForegroundColor Green

# 5. Source zip
$srcZipPath = Join-Path $publishDir "KillerPDF-$Version-src.zip"
if (-not [IO.File]::Exists($srcZipPath)) {
    throw "The exact source archive for $Version is missing: $srcZipPath"
}
$srcZip = Get-Item -LiteralPath $srcZipPath
Write-Host "`n==> Source zip: $($srcZip.FullName)" -ForegroundColor Green

# 6. Write SHA256SUMS.txt
# Written into the publish folder next to all public executables and the source archive, so every file you
# upload to the GitHub release is in one place. The updater reads this from the release assets.
$sumsPath = Join-Path $publishDir "SHA256SUMS.txt"
if ($PublishOnly -and (Test-Path $sumsPath)) {
    # Keep the full-run file only after proving it belongs to these exact artifacts.
    $srcHash = (Get-FileHash $srcZip.FullName -Algorithm SHA256).Hash
    $sumsRaw = Get-Content -LiteralPath $sumsPath -Raw
    foreach ($expected in @(
        @{ Name = 'KillerPDF.exe'; Hash = $installerHash },
        @{ Name = 'KillerPDF-Portable.exe'; Hash = $portableHash },
        @{ Name = 'KillerPDF-Store.exe'; Hash = $storeHash },
        @{ Name = [IO.Path]::GetFileName($linuxDeb); Hash = $debHash },
        @{ Name = [IO.Path]::GetFileName($linuxRpm); Hash = $rpmHash },
        @{ Name = [IO.Path]::GetFileName($linuxTgz); Hash = $tgzHash },
        @{ Name = [IO.Path]::GetFileName($linuxAppImage); Hash = $appImageHash },
        @{ Name = [IO.Path]::GetFileName($androidApk); Hash = $apkHash },
        @{ Name = $srcZip.Name; Hash = $srcHash }
    )) {
        $pattern = '(?im)^' + [regex]::Escape($expected.Name) + '\s+' + [regex]::Escape($expected.Hash) + '\s*$'
        if ($sumsRaw -notmatch $pattern) {
            throw "SHA256SUMS.txt does not match $($expected.Name). Run a full release build before publishing."
        }
    }
    if ($sumsRaw -notmatch ('(?m)^Version\s+' + [regex]::Escape($Version) + '\s*$')) {
        throw "SHA256SUMS.txt does not name version $Version. Run a full release build before publishing."
    }
    Write-Host "`n==> PublishOnly: existing checksums match the exact release artifacts." -ForegroundColor Green
} else {
$lines    = [System.Collections.Generic.List[string]]::new()
# The Linux AppImage update takes only a signed list that names the release it is offered, so an older signed list can't
# take it back a version (Linux/Kit/LinuxUpdateRules.cs SignedReleaseIsNewer).
$lines.Add("Version  $Version")
$lines.Add("KillerPDF.exe           $installerHash")
$lines.Add("KillerPDF-Portable.exe  $portableHash")
$lines.Add("KillerPDF-Store.exe     $storeHash")
$lines.Add("$([IO.Path]::GetFileName($linuxDeb))  $debHash")
$lines.Add("$([IO.Path]::GetFileName($linuxRpm))  $rpmHash")
$lines.Add("$([IO.Path]::GetFileName($linuxTgz))  $tgzHash")
$lines.Add("$([IO.Path]::GetFileName($linuxAppImage))  $appImageHash")
$lines.Add("$([IO.Path]::GetFileName($androidApk).PadRight(23)) $apkHash")
if ($srcZip) {
    $srcHash = (Get-FileHash $srcZip.FullName -Algorithm SHA256).Hash
    $lines.Add("$($srcZip.Name.PadRight(23)) $srcHash")
}
[System.IO.File]::WriteAllLines($sumsPath, $lines, [System.Text.UTF8Encoding]::new($false))
Write-Host "`n==> SHA256SUMS.txt written to: $sumsPath" -ForegroundColor Green
}

# 6b. Sign SHA256SUMS.txt with the package key; the Linux AppImage update checks it (KillerUI 401c7a2). The kit takes only
# a binary detached signature with SHA-512, so there is no --armor and the digest is named.
$sigPath = "$sumsPath.sig"
if ($PublishOnly -and (Test-Path $sigPath)) {
    Assert-PackageSignature $sigPath $sumsPath $packageKey "SHA256SUMS.txt.sig is not the package key's signature of SHA256SUMS.txt. Run a full release build before publishing."
    Write-Host "`n==> PublishOnly: SHA256SUMS.txt.sig verifies." -ForegroundColor Green
} elseif ($SkipSign) {
    Remove-Item -LiteralPath $sigPath -ErrorAction SilentlyContinue
    Write-Host "`n==> -SkipSign: SHA256SUMS.txt is not signed with the package key." -ForegroundColor Yellow
} else {
    $passphrase = [KillerTools.PackageSecret]::Read('KillerTools.PackageSigningPassphrase')
    if (-not $passphrase) { throw 'The package key''s passphrase is not in Credential Manager as KillerTools.PackageSigningPassphrase.' }
    Remove-Item -LiteralPath $sigPath -ErrorAction SilentlyContinue
    try {
        $passphrase | & wsl.exe --exec gpg --batch --yes --pinentry-mode loopback --passphrase-fd 0 --digest-algo SHA512 `
            --local-user $packageKey --detach-sign --output (ConvertTo-WslPath $sigPath) (ConvertTo-WslPath $sumsPath)
    } finally { $passphrase = $null }
    if ($LASTEXITCODE -ne 0 -or -not (Test-Path $sigPath)) { throw 'Signing SHA256SUMS.txt with the package key failed.' }
    Assert-PackageSignature $sigPath $sumsPath $packageKey 'The new SHA256SUMS.txt.sig is not the package key''s signature.'
    Write-Host "`n==> SHA256SUMS.txt signed with the package key: $sigPath" -ForegroundColor Green
}

# 7. Summary
Write-Host "`n==============================================================" -ForegroundColor Cyan
Write-Host   "  KillerPDF release artifacts" -ForegroundColor White
Write-Host   "  SETUP   : $installerExe"
Write-Host   "  PORTABLE: $portableExe"
Write-Host   "  DEB     : $linuxDeb"
Write-Host   "  RPM     : $linuxRpm"
Write-Host   "  TAR.GZ  : $linuxTgz"
Write-Host   "  APPIMAGE: $linuxAppImage"
Write-Host   "  ANDROID : $androidApk"
if ($srcZip) { Write-Host "  SRC  : $($srcZip.FullName)" }
Write-Host   ""
Write-Host   "  SHA256 (Setup)      : $installerHash" -ForegroundColor Green
Write-Host   "  SHA256 (Portable)   : $portableHash" -ForegroundColor Green
Write-Host   ""
Write-Host   "  Signer : $actualCN"
Write-Host   "  Thumbprint: $actualThumb"
Write-Host   ""
Write-Host   "  pdf-landing's hero (version/date) and checksums list are updated automatically"
Write-Host   "  in the publish preflight below - no hand-pasting."
Write-Host "==============================================================" -ForegroundColor Cyan

# ============================================================================
# Publish phases (ported from the KillerNotes release script): notes from the
# CHANGELOG, git preflight, tag + push, and GitHub release. Publishing the release triggers
# .github/workflows/winget-release.yml, the single WinGet submission path.
# ============================================================================

# 8. Version + publish preflight
Write-Host "`n==> Publish preflight..." -ForegroundColor Cyan
$csprojRaw = Get-Content -Path $proj -Raw
if ($csprojRaw -notmatch '<Version>([0-9]+\.[0-9]+\.[0-9]+)</Version>') {
    throw "No <Version>x.y.z</Version> found in KillerPDF.csproj"
}
$Version = $Matches[1]
$Tag = "v$Version"
Write-Host "    Version: $Version (tag $Tag)"

Push-Location $PSScriptRoot
try {
    $defaultBranch = Get-DefaultBranch
    if (-not $defaultBranch) { throw "Could not determine the default branch from origin" }
    Write-Host "    Default branch: $defaultBranch"
    $branch = (git rev-parse --abbrev-ref HEAD).Trim()
    if ($branch -ne $defaultBranch) { throw "On branch '$branch', expected $defaultBranch" }
    $dirty = git status --porcelain
    if ($dirty) { throw "Working tree is not clean. Commit or stash first:`n$($dirty -join "`n")" }
    # The README and landing commits below stay local until the publish phase, so the remote is
    # compared with the commit the release started from, not with HEAD.
    $releaseBase = (git rev-parse HEAD).Trim()

    # Keep the README's GPL3 source link pointed at the current release - it
    # names the versioned -src.zip, so it goes stale on every version bump.
    # ReadAllText/WriteAllText: UTF-8 no BOM, PS 5.1-safe (absolute paths).
    $readmePath = Join-Path $PSScriptRoot 'README.md'
    $readmeRaw  = [System.IO.File]::ReadAllText($readmePath)
    $readmeNew  = $readmeRaw -replace 'releases/download/v[0-9]+\.[0-9]+\.[0-9]+/KillerPDF-[0-9]+\.[0-9]+\.[0-9]+-src\.zip', "releases/download/v$Version/KillerPDF-$Version-src.zip"
    if ($readmeNew -ne $readmeRaw) {
        if ($DryRun) {
            Write-Host "    DryRun: README source link is stale, would update it to $Tag" -ForegroundColor Yellow
        } else {
            Write-Host "    Updating README source link to $Tag"
            [System.IO.File]::WriteAllText($readmePath, $readmeNew)
            git commit --only README.md -m "v${Version} - docs: point README source link at release" --quiet
            if ($LASTEXITCODE -ne 0) { throw "README source-link commit failed" }
        }
    }

    # Landing page release info (pdf-landing)
    # Ported from Killendar's release.ps1 step 7 (the family standard - KillerNotes has it
    # too; KillerPDF was the odd one out and its hero went stale by hand every release).
    # killerpdf.net is a MANUAL Cloudflare Pages drop, so nothing here deploys - the hero
    # block (version, released) and checksums dialog, the verEgg footer on every page, and the
    # translated footers in kp-i18n.js are rewritten and committed BEFORE the tag.
    # Two site-specific differences from Killendar's copy: the hash is stored LOWERCASE
    # here, and the size row is the exact size with no '~' prefix. ReadAllText/WriteAllText keep the files
    # BOM-less UTF-8 (PS 5.1 Set-Content -Encoding UTF8 adds a BOM).
    # ONE source of truth for the release date: the csproj <ReleaseDate> the preflight
    # already checked against the CHANGELOG - Get-Date would stamp whatever day the script
    # happened to run.
    if ($csprojRaw -notmatch '<ReleaseDate>([0-9]{4}-[0-9]{2}-[0-9]{2})</ReleaseDate>') {
        throw "No <ReleaseDate>yyyy-MM-dd</ReleaseDate> found in KillerPDF.csproj"
    }
    $releaseDate = $Matches[1]
    $siteDir     = Join-Path $PSScriptRoot 'pdf-landing'

    $indexPath = Join-Path $siteDir 'index.html'
    $indexRaw  = [System.IO.File]::ReadAllText($indexPath)
    $indexNew  = $indexRaw
    $releaseFields = @(
        @{ Pattern = '(<span class="k"[^>]*>version</span>&nbsp;<span class="v">)KillerPDF v[0-9]+\.[0-9]+\.[0-9]+'; Value = "KillerPDF v$Version" },
        @{ Pattern = '(<span class="k"[^>]*>released</span>&nbsp;<span class="v">)[0-9]{4}-[0-9]{2}-[0-9]{2}'; Value = $releaseDate },
        @{ Pattern = '(<p class="sums-ver">)KillerPDF v[0-9]+\.[0-9]+\.[0-9]+'; Value = "KillerPDF v$Version" }
    )
    foreach ($field in $releaseFields) {
        if ([regex]::Matches($indexNew, $field.Pattern).Count -ne 1) {
            throw "Expected exactly one landing release field matching: $($field.Pattern)"
        }
        $indexNew = $indexNew -replace $field.Pattern, ('${1}' + $field.Value)
    }

    # The checksums dialog lists every download. The block between its two markers is rewritten whole,
    # so a file added or dropped here never leaves a stale row behind. A hash is two lines of 32, stored
    # lowercase. The source archive already exists at this point, so it is listed too.
    function Format-SumRow([string]$File, [string]$Label, [string]$Path, [string]$Hash) {
        $h  = $Hash.ToLower()
        $mb = [string]::Format([Globalization.CultureInfo]::InvariantCulture, '{0:N2} MB', (Get-Item -LiteralPath $Path).Length / 1MB)
        return '<div class="sum"><span class="sum-file">' + $File + '</span><span class="sum-meta">' + $Label + ', ' + $mb +
            '</span><span class="v hash">' + $h.Substring(0, 32) + '<br>' + $h.Substring(32, 32) + '</span></div>'
    }
    $sumRows = @(
        (Format-SumRow 'KillerPDF.exe' 'Windows installer' $installerExe $installerHash),
        (Format-SumRow 'KillerPDF-Portable.exe' 'Windows portable' $portableExe $portableHash),
        (Format-SumRow 'KillerPDF-Store.exe' 'Windows Store installer' $storeExe $storeHash),
        (Format-SumRow ([IO.Path]::GetFileName($linuxDeb)) 'Linux x64 (.deb)' $linuxDeb $debHash),
        (Format-SumRow ([IO.Path]::GetFileName($linuxRpm)) 'Linux x64 (.rpm)' $linuxRpm $rpmHash),
        (Format-SumRow ([IO.Path]::GetFileName($linuxTgz)) 'Linux x64 (.tar.gz)' $linuxTgz $tgzHash),
        (Format-SumRow ([IO.Path]::GetFileName($linuxAppImage)) 'Linux x64 AppImage' $linuxAppImage $appImageHash),
        (Format-SumRow ([IO.Path]::GetFileName($androidApk)) 'Android 10 or newer' $androidApk $apkHash),
        (Format-SumRow $srcZip.Name 'Source code (zip)' $srcZip.FullName $srcHash)
    ) -join "`n"
    $sumsPattern = '(?s)(<!-- sums: release\.ps1 writes this list -->\r?\n).*?(\r?\n<!-- /sums -->)'
    if ([regex]::Matches($indexNew, $sumsPattern).Count -ne 1) {
        throw "Expected exactly one checksums list matching: $sumsPattern"
    }
    $indexNew = [regex]::Replace($indexNew, $sumsPattern, ('${1}' + $sumRows.Replace('$', '$$') + '${2}'))

    if (-not $ReuseDryRun) {
        [IO.Directory]::CreateDirectory($validationDirectory) | Out-Null
        Copy-Item -LiteralPath (Join-Path $testResultsDirectory 'engine.trx') -Destination $engineTrxPath -Force
        Assert-ReleaseTestResult $engineTrxPath 'KillerPdf.Engine.Tests.dll'
    }
    & (Join-Path $PSScriptRoot 'build/Update-EngineSiteFacts.ps1') -TrxPath $engineTrxPath -DryRun:$DryRun

    if ($DryRun) {
        Write-Host "    DryRun: would write these release facts to pdf-landing and commit:" -ForegroundColor Yellow
        Write-Host "      version  : KillerPDF v$Version"
        Write-Host "      released : $releaseDate"
        Write-Host "      checksums: $(([regex]::Matches($sumRows, 'sum-file">([^<]*)') | ForEach-Object { $_.Groups[1].Value }) -join ', ')"
        Write-Host "      verEgg   : v$Version on index, help, technical, engine, about + kp-i18n.js"
    } else {
        if ($indexNew -ne $indexRaw) { [System.IO.File]::WriteAllText($indexPath, $indexNew) }

        # Footer version on every page, plus the translated footer strings in kp-i18n.js
        # (their verEgg span is spelled with escaped quotes there, hence the \\? in the
        # pattern matching both id="verEgg" and id=\"verEgg\").
        foreach ($page in @((Get-ChildItem $siteDir -Filter '*.html').Name) + @('kp-i18n.js')) {
            $p = Join-Path $siteDir $page
            if (-not (Test-Path $p)) { continue }
            $raw = [System.IO.File]::ReadAllText($p)
            $new = $raw -replace '(id=\\?"verEgg\\?"[^>]*>)v[0-9]+\.[0-9]+\.[0-9]+', ('${1}' + "v$Version")
            if ($new -ne $raw) { [System.IO.File]::WriteAllText($p, $new) }
        }

        $siteDirty = git status --porcelain pdf-landing
        if ($siteDirty) {
            $siteCommitFiles = @(Get-ChildItem -LiteralPath $siteDir -Filter '*.html' -File -Recurse | ForEach-Object { $_.FullName }) +
                @((Join-Path $siteDir 'kp-i18n.js'), (Join-Path $siteDir 'engine/engine-site-facts.js'))
            git add -- @siteCommitFiles
            if ($LASTEXITCODE -ne 0) { throw "Landing page staging failed. Nothing was pushed or published." }
            git commit --only @siteCommitFiles -m "v${Version} - docs: update landing release info" --quiet
            if ($LASTEXITCODE -ne 0) { throw "Landing page commit failed" }
            Write-Host "    pdf-landing updated to v$Version (pushed with the release)"
            Write-Host "    Remember: killerpdf.net does NOT auto-deploy. Drag pdf-landing/ into Cloudflare Pages." -ForegroundColor Yellow
        } else {
            Write-Host "    pdf-landing already current"
        }

        # Facts the site states in PROSE, which no other gate can reach. Edit-SiteFact keeps
        # version, size and hash honest, and OcrCatalogTests keeps the app's OCR list matching
        # Strings\, but a sentence like "OCR supports ten languages" is just words in a paragraph.
        # That one was wrong for two releases and nothing noticed, so the count is compared to the
        # copy here. Silent when the page agrees; only speaks up on a mismatch.
        $localeCount = @(Get-ChildItem (Join-Path $PSScriptRoot 'Strings') -Filter '*.xaml').Count
        $numberWords = @{
            'eight' = 8; 'nine' = 9; 'ten' = 10; 'eleven' = 11; 'twelve' = 12
            'thirteen' = 13; 'fourteen' = 14; 'fifteen' = 15; 'sixteen' = 16
        }
        $sitePages = @('index.html', 'help.html', 'technical.html', 'about.html') |
            ForEach-Object { Join-Path $PSScriptRoot "pdf-landing\$_" } | Where-Object { Test-Path $_ }
        $claimMismatches = @()
        foreach ($page in $sitePages) {
            # Only sentences about INTERFACE or OCR languages. "fifteen languages" in a sentence
            # about syntax highlighting is a different count and must not be flagged.
            $hits = Select-String -Path $page -Pattern '(?i)\b(\w+)\s+(?:languages|locales)\b' -AllMatches
            foreach ($hit in $hits) {
                if ($hit.Line -notmatch '(?i)OCR|interface|localiz|locale|translated') { continue }
                foreach ($m in $hit.Matches) {
                    $word = $m.Groups[1].Value
                    $claimed = if ($numberWords.ContainsKey($word.ToLower())) { $numberWords[$word.ToLower()] }
                               elseif ($word -match '^\d+$') { [int]$word } else { $null }
                    if ($null -ne $claimed -and $claimed -ne $localeCount) {
                        $claimMismatches += "      $(Split-Path $page -Leaf):$($hit.LineNumber) says '$($m.Value)' but $localeCount locales ship"
                    }
                }
            }
        }
        if ($claimMismatches.Count) {
            Write-Host ""
            Write-Warning "Landing-page copy disagrees with the shipped locale count:"
            $claimMismatches | Sort-Object -Unique | ForEach-Object { Write-Host $_ -ForegroundColor Yellow }
            Write-Host "      Fix the copy, or confirm the sentence is about something else." -ForegroundColor Yellow
        }
    }

    git fetch origin $defaultBranch --quiet
    if ($LASTEXITCODE -ne 0) { throw "Could not refresh origin before release publication. Nothing was pushed or published." }
    if ($releaseBase -ne (git rev-parse "origin/$defaultBranch").Trim()) {
        if ($DryRun) { Write-Warning "Local $defaultBranch and origin/$defaultBranch differ. A real release requires pushing or pulling first." }
        else { throw "origin/$defaultBranch moved while the release ran. Pull, then run the release again. Local release commits were not pushed." }
    }
    if (git tag --list $Tag) { throw "Tag $Tag already exists" }
    if (git ls-remote --tags origin $Tag) { throw "Tag $Tag already exists on origin" }

    # A red test cannot ship. Same gate as the date checks above - fail the release, not a reminder.
    if (-not $ReuseDryRun) {
        [IO.Directory]::CreateDirectory($validationDirectory) | Out-Null
        Copy-Item -LiteralPath (Join-Path $testResultsDirectory 'desktop.trx') -Destination $desktopTrxPath -Force
        Assert-ReleaseTestResult $desktopTrxPath 'KillerPDF.Tests.dll'
        Write-Host "    Desktop unit tests passed in test.ps1" -ForegroundColor Green
    }

    Write-Host "    Preflight OK" -ForegroundColor Green

    # The Microsoft Store listing installs KillerPDF-Store.exe, which the Cloudflare Worker serves
    # from this release at killerpdf.net/store. Check the Store credentials and that no submission
    # is in progress now, so a problem stops the release before anything is published.
    $storeScript = Join-Path $PSScriptRoot 'store\Submit-StoreRelease.ps1'
    $storeArgs = @{ ProductId = 'XPDCHHP2XLG338'; PackageUrl = "https://killerpdf.net/store/$Version/KillerPDF-Store.exe" }
    if (-not $SkipStoreSubmission) { & $storeScript @storeArgs -PreflightOnly }
    else { Write-Host '    Microsoft Store preflight and submission skipped.' -ForegroundColor Yellow }

    # 9. Release notes from the CHANGELOG section
    Write-Host "`n==> Extracting release notes from CHANGELOG.md..." -ForegroundColor Cyan
    $clLines = Get-Content -Path (Join-Path $PSScriptRoot 'CHANGELOG.md')
    $notes = New-Object System.Collections.Generic.List[string]
    $inSection = $false
    foreach ($line in $clLines) {
        if ($line -match "^## \[$([regex]::Escape($Version))\]") { $inSection = $true; continue }
        if ($inSection -and $line -match '^## \[') { break }
        if ($inSection) { $notes.Add($line) }
    }
    if ($notes.Count -eq 0) { throw "Could not extract [$Version] notes from CHANGELOG.md" }
    $notesFile = Join-Path $env:TEMP "KillerPDF-$Version-notes.md"
    $notes -join "`r`n" | Set-Content -Path $notesFile -Encoding UTF8
    Write-Host "    Notes written to $notesFile ($($notes.Count) lines)"

    if ($DryRun) {
        if (-not $PublishOnly) {
            if ($releaseValidationHead -ne (git rev-parse HEAD).Trim() -or (git status --porcelain)) {
                throw 'Source changed during the dry run. Commit changes and run a full signed -DryRun again.'
            }
            Save-ReleaseDryRun -PublishDirectory $publishDir -Version $Version -SourceCommit $releaseValidationHead -Signed (-not $SkipSign)
            Write-Host "    Dry-run validation record: $(Join-Path $publishDir 'release-validation.json')"
        }
        Write-Host "`n==> DryRun: stopping before tag and release." -ForegroundColor Yellow
        Write-Host "    Would tag $Tag, push it, and publish Setup, Portable, the Microsoft Store installer, the Linux .deb, .rpm, .tar.gz and AppImage, the Android app, the source archive, SHA256SUMS.txt and SHA256SUMS.txt.sig, then add the .deb and .rpm to packages.killertools.net."
        exit 0
    }

    # 10. Publish. Every check above has passed; this is the first change outside this checkout.
    # Each step says what is already public if it fails, so the release can be finished by hand.
    if ($ReuseDryRun) {
        # A concurrent build must not replace the tested bytes during publish preparation.
        $null = Read-ReleaseDryRun -PublishDirectory $publishDir -Version $Version -SourceCommit $releaseBase
    }
    Write-Host "`n==> Checking WinGet fork synchronization..." -ForegroundColor Cyan
    gh api --method POST repos/SteveTheKiller/winget-pkgs/merge-upstream -f branch=master
    if ($LASTEXITCODE -ne 0) {
        throw "WinGet fork synchronization failed. Nothing has been pushed or published; resolve the GitHub API error above and run the release again."
    }

    if ((git rev-parse HEAD).Trim() -ne $releaseBase) {
        Write-Host "`n==> Pushing the README and landing release commits..." -ForegroundColor Cyan
        git push origin $defaultBranch --quiet
        if ($LASTEXITCODE -ne 0) { throw "Pushing the release commits failed. Nothing is tagged or published yet; push $defaultBranch, then run the release again." }
    }

    Write-Host "`n==> Tagging $Tag..." -ForegroundColor Cyan
    git tag -a $Tag -m "KillerPDF $Tag"
    if ($LASTEXITCODE -ne 0) { throw "Tag creation failed. No release tag was pushed or published." }
    git push origin $Tag
    if ($LASTEXITCODE -ne 0) { throw "Tag push failed. The release commits are on origin/$defaultBranch but no tag or release exists; push $Tag and create the release, or delete the local tag and run again." }

    # 11. GitHub release
    Write-Host "`n==> Creating GitHub release..." -ForegroundColor Cyan
    $assets = @($installerExe, $portableExe, $storeExe, $linuxDeb, $linuxRpm, $linuxTgz, $linuxAppImage, $androidApk)
    if ($srcZip) { $assets += $srcZip.FullName }
    if (Test-Path $sumsPath) { $assets += $sumsPath; $assets += $sigPath }
    gh release create $Tag @assets --title "KillerPDF $Tag" --notes-file $notesFile --verify-tag
    if ($LASTEXITCODE -ne 0) { throw "gh release create failed. $Tag is pushed; create the release for it with the same assets and notes." }

    # The shared Killer Tools package repository. Like the Store step, a failure here is reported with
    # the retry command, because the release is already public.
    Write-Host "`n==> Adding the Linux packages to packages.killertools.net..." -ForegroundColor Cyan
    $packageRepo = Join-Path (Split-Path $PSScriptRoot -Parent) 'killertools-apt\Publish-Release.ps1'
    try { & $packageRepo -Repo KillerPDF -Tag $Tag -Deb $linuxDeb -Rpm $linuxRpm }
    catch {
        Write-Warning "packages.killertools.net was not updated: $($_.Exception.Message)"
        Write-Host "Retry only this step with:" -ForegroundColor Yellow
        Write-Host "  & '$packageRepo' -Repo KillerPDF -Tag $Tag -Deb '$linuxDeb' -Rpm '$linuxRpm'" -ForegroundColor Yellow
    }

    Write-Host "`n==> Refreshing thekiller.net software page..." -ForegroundColor Cyan
    gh workflow run deploy.yml --repo SteveTheKiller/thekiller-site
    if ($LASTEXITCODE -ne 0) {
        Write-Warning "The release is published, but thekiller.net refresh could not be started. Run: gh workflow run deploy.yml --repo SteveTheKiller/thekiller-site"
    }

    if (-not $SkipStoreSubmission) {
        Write-Host "`n==> Submitting $Tag to the Microsoft Store..." -ForegroundColor Cyan
        # The GitHub release is already published, so a Store failure is reported with the exact retry
        # command rather than failing the release.
        try { & $storeScript @storeArgs }
        catch {
            Write-Warning "The Microsoft Store submission did not finish: $($_.Exception.Message)"
            Write-Warning "Retry only the Store step with: & '$storeScript' -ProductId $($storeArgs.ProductId) -PackageUrl $($storeArgs.PackageUrl)"
        }
    }

    Write-Host "`n==> Release $Tag published:" -ForegroundColor Green
    Write-Host "    The WinGet Release workflow will submit this version once from GitHub Actions."
    gh release view $Tag --json url --jq '.url'
} finally {
    Pop-Location
}

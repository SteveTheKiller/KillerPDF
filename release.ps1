#Requires -Version 7
# release.ps1 - releases the KillerPDF version named in KillerPDF.csproj.
#
#   .\release.ps1                      # the release
#   .\release.ps1 -DryRun              # a rehearsal: everything up to step 9, signed
#   .\release.ps1 -ReuseDryRun         # the release, with the exact files the last signed rehearsal made
#   .\release.ps1 -DryRun -SkipSign    # a rehearsal without signing
#
# The steps, their messages, the signing and the publishing come from build\kit\ReleaseSteps.ps1, which is the same in
# every Killer app. This file holds what only KillerPDF needs. Everything has to be committed and on origin first, and
# nothing leaves this PC before step 10.
#
# No tests run here. test.ps1 does that, and step 2 reads the results it saved.
#
# WinGet, Chocolatey and NuGet are left out on purpose. Their workflows in .github/workflows start by themselves when the
# release is published, so submitting here too would do it twice.

[CmdletBinding()]
param(
    [switch]$DryRun,
    # SHA1 thumbprint of the code-signing certificate (40 hex characters). Without it the certificate is found by name.
    [string]$CertThumbprint = '',
    [string]$CertName = 'Open Source Developer Stephen Riley',
    [switch]$SkipSign,
    # Publishes what the last signed -DryRun made from this commit. Nothing is built or signed again.
    [switch]$ReuseDryRun,
    # Leaves the Microsoft Store alone. The Store installer is still built and put on the GitHub release.
    [switch]$SkipStoreSubmission
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
Set-Location -Path $PSScriptRoot
. (Join-Path $PSScriptRoot 'build\kit\ReleaseSteps.ps1')
. (Join-Path $PSScriptRoot 'build\payload-security.ps1')
. (Join-Path $PSScriptRoot 'build\release-validation.ps1')

# The pages step 8 rewrites, as Git spells them. A rerun accepts an unpushed docs commit that touches only these.
$factFiles = @(git ls-files -- README.md 'pdf-landing/*.html' pdf-landing/kp-i18n.js 'pdf-landing/i18n/*-site.js' pdf-landing/engine/engine-site-facts.js)

# The scripts in build throw, and so do the functions below them, which build\Test-*.ps1 runs against made-up files.
function Invoke-Check([scriptblock]$Check, [string]$Failure = '') {
    try { & $Check } catch { Fail "$Failure$($_.Exception.Message)" }
}

function Assert-ReleaseReadme([string]$Text) {
    if ($Text -match 'Development\s+build') { throw 'README still contains Development build text.' }
    $sourceLink = 'https://github\.com/SteveTheKiller/KillerPDF/releases/download/v(?<sourceVersion>[0-9]+\.[0-9]+\.[0-9]+)/KillerPDF-\k<sourceVersion>-src\.zip'
    if ($Text -notmatch $sourceLink) { throw 'README is missing a versioned KillerPDF corresponding-source archive link.' }
}

function Assert-ReleaseStoreListing([string]$Text) {
    if ($Text -match 'PDFium') { throw 'The Store listing still contains a stale PDFium reference.' }
}

function Assert-ReleaseArtifactVersion([string]$Path, [string]$ExpectedVersion) {
    if (-not [IO.File]::Exists($Path)) { throw "Release artifact not found at: $Path" }
    $actualVersion = [Reflection.AssemblyName]::GetAssemblyName($Path).Version.ToString()
    if ($actualVersion -ne $ExpectedVersion) {
        throw "Release artifact $([IO.Path]::GetFileName($Path)) is version $actualVersion, expected $ExpectedVersion. Rebuild before publishing."
    }
}

# The finished installers: their version, their signatures and the ones inside them, then a start of the portable app
# and a start of the installed one, in a folder of its own.
function Test-ReleaseArtifacts(
    [string]$InstallerPath,
    [string]$PortablePath,
    [string]$StorePath,
    [string]$ExpectedVersion,
    [bool]$RequireValidSignature,
    [bool]$SkipStartupChecks = $false
) {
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
        Write-Host '    The versions and signatures are right. The rehearsal already started the apps.' -ForegroundColor Green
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
        if ($installProcess.ExitCode -ne 0) { throw "Signed installer smoke test failed with exit code $($installProcess.ExitCode)." }

        $installedExe = Join-Path $installRoot 'KillerPDF.App.exe'
        Assert-ReleaseArtifactVersion (Join-Path $installRoot 'KillerPDF.App.dll') $ExpectedVersion
        if (-not [IO.File]::Exists($installedExe)) { throw 'Signed installer smoke test did not install KillerPDF.App.exe.' }
        if ($RequireValidSignature) { Assert-FirstPartyPayloadSignatures $installRoot }
        & (Join-Path $PSScriptRoot 'build\Test-GuiStartup.ps1') -ExePath $installedExe
    }
    finally {
        [Environment]::SetEnvironmentVariable('KILLERPDF_TEST_INSTALL_ROOT', $previousTestRoot)
        [Environment]::SetEnvironmentVariable('KILLERPDF_SKIP_REGISTRATION', $previousSkipRegistration)
        if ([IO.Directory]::Exists($installRoot)) { [IO.Directory]::Delete($installRoot, $true) }
    }
    Write-Host '    The portable app, the installer and the installed app all start' -ForegroundColor Green
}

# A Linux AppImage update takes only a list that names the release it is offered, so an older signed list can't pass for a
# new one. The source zip has one space less than the rest.
function Get-ReleaseChecksumLines([string]$Version, [string[]]$Paths) {
    "Version  $Version"
    foreach ($path in $Paths) {
        $name = [IO.Path]::GetFileName($path)
        $gap = if ($name.EndsWith('-src.zip')) { ' ' } else { '  ' }
        $name.PadRight(22) + $gap + (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash
    }
}

function Assert-ReleaseChecksums([string]$SumsFile, [string]$Version, [string[]]$Paths) {
    $sums = [IO.File]::ReadAllText($SumsFile)
    foreach ($path in $Paths) {
        $name = [IO.Path]::GetFileName($path)
        $line = '(?im)^' + [regex]::Escape($name) + '\s+' + (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash + '\s*$'
        if ($sums -notmatch $line) { throw "SHA256SUMS.txt does not match $name. Run a full signed -DryRun again." }
    }
    if ($sums -notmatch ('(?m)^Version\s+' + [regex]::Escape($Version) + '\s*$')) {
        throw "SHA256SUMS.txt does not name version $Version. Run a full signed -DryRun again."
    }
}

# kp-i18n.js holds the texts of the landing page. Object.assign lines further down add to them when the page loads, and so
# do the other i18n files, each with a list of keys followed by one list of texts per language. Every key the pages use
# needs a text in every language.
function Assert-LandingTranslations([string]$Folder) {
    $source = Get-Content -Path (Join-Path $Folder 'kp-i18n.js') -Raw
    $dictionary = [regex]::Match($source, '(?s)^var I18N = (?<json>\{.*?\n\});')
    if (-not $dictionary.Success) { Fail 'The landing page texts in kp-i18n.js could not be read.' }
    $site = $dictionary.Groups['json'].Value | ConvertFrom-Json -AsHashtable
    if (-not $site.Count) { Fail 'kp-i18n.js has no languages in it.' }
    foreach ($patch in [regex]::Matches($source, '(?s)Object\.assign\(I18N\["(?<language>[^"]+)"\],\s*\{(?<body>.*?)\}\);')) {
        $texts = $site[$patch.Groups['language'].Value]
        if ($null -eq $texts) { continue }
        foreach ($pair in [regex]::Matches($patch.Groups['body'].Value, '(?:"(?<key>[^"]+)"|(?<key>[A-Za-z_][A-Za-z0-9_]*))\s*:\s*"(?<text>(?:[^"\\]|\\.)*)"')) {
            $texts[$pair.Groups['key'].Value] = $pair.Groups['text'].Value
        }
    }
    $string = '(?:(?<quote>["''])(?<text>(?:(?!\k<quote>)[^\\]|\\.)*)\k<quote>)'
    $name = '(?m)^\s*["'']?(?<language>[a-z]{2}(?:-[a-z]{2})?)["'']?\s*:\s*'
    foreach ($file in Get-ChildItem $Folder -Filter '*i18n*.js' | Where-Object Name -ne 'kp-i18n.js') {
        $source = Get-Content -LiteralPath $file.FullName -Raw
        # The privacy files call Simplified Chinese zh and Traditional zht. Everywhere else they are zh-cn and zh.
        if ($file.Name -like 'privacy-*') { $source = $source -replace '(?m)^(\s*)zh:', '$1"zh-cn":' -replace '(?m)^(\s*)zht:', '$1zh:' }
        $tables = [regex]::Matches($source, '(?s)var \w*keys = (?<keys>\[[^\]]*\]);\s*var \w+ = \{(?<lists>.*?)\n  \};', 'IgnoreCase')
        if ($tables.Count -ne [regex]::Matches($source, 'var \w*keys = \[', 'IgnoreCase').Count) { Fail "$($file.Name) has a key list but no texts the release can read." }
        foreach ($table in $tables) {
            $keys = @([regex]::Matches($table.Groups['keys'].Value, $string) | ForEach-Object { $_.Groups['text'].Value })
            foreach ($list in [regex]::Matches($table.Groups['lists'].Value, "$name\[\s*(?:$string\s*,?\s*)*\]")) {
                $texts = $site[$list.Groups['language'].Value]
                if ($null -eq $texts) { continue }
                $values = @($list.Groups['text'].Captures | ForEach-Object Value)
                if ($values.Count -ne $keys.Count) { Fail "$($file.Name) has $($values.Count) texts for $($list.Groups['language'].Value), not $($keys.Count)." }
                for ($i = 0; $i -lt $keys.Count; $i++) { $texts[$keys[$i]] = $values[$i] }
            }
        }
        # The app's own paragraph in the Privacy section is one text per language, without a key list.
        if ($file.Name -ne 'privacy-app-i18n.js') { continue }
        foreach ($text in [regex]::Matches($source, "$name$string")) {
            $texts = $site[$text.Groups['language'].Value]
            if ($null -ne $texts) { $texts['priv_app'] = $text.Groups['text'].Value }
        }
    }

    $used = [System.Collections.Generic.HashSet[string]]::new()
    foreach ($file in Get-ChildItem $Folder -File | Where-Object Extension -in '.html', '.js') {
        $text = Get-Content -LiteralPath $file.FullName -Raw
        if ($file.Extension -eq '.html') { foreach ($match in [regex]::Matches($text, 'data-i18n="([^"]+)"')) { [void]$used.Add($match.Groups[1].Value) } }
        foreach ($match in [regex]::Matches($text, '\bui_Key_[A-Za-z0-9_]+\b')) { [void]$used.Add($match.Value) }
    }
    foreach ($language in $site.Keys) {
        $texts = $site[$language]
        $missing = @(foreach ($key in $used) { if (-not $texts.ContainsKey($key)) { $key } })
        $empty = @(foreach ($key in $used) { if ($texts.ContainsKey($key) -and [string]::IsNullOrWhiteSpace([string]$texts[$key])) { $key } })
        if ($missing.Count -or $empty.Count) {
            Fail "The landing page in $language is not complete: missing=$($missing.Count), empty=$($empty.Count) ($(($missing + $empty | Select-Object -First 10) -join ', '))"
        }
    }
    Write-Host "    Landing page: $($used.Count) keys in $($site.Count) languages"
}

# ---------------------------------------------------------------------------------------------------------------------
Step 1    # Reading the version and options
Assert-ReleaseOptions -DryRun:$DryRun -SkipSign:$SkipSign
if ($ReuseDryRun -and $SkipSign) { Fail '-ReuseDryRun publishes signed files, so it does not go with -SkipSign.' }
$proj = Join-Path $PSScriptRoot 'KillerPDF.csproj'
$csproj = Get-Content -Path $proj -Raw
if ($csproj -notmatch '<Version>([0-9]+\.[0-9]+\.[0-9]+)</Version>') { Fail 'KillerPDF.csproj has no <Version>x.y.z</Version>.' }
$Version = $Matches[1]
$Tag = "v$Version"
$expectedAssemblyVersion = "$Version.0"
if ($csproj -notmatch '<ReleaseDate>([0-9]{4}-[0-9]{2}-[0-9]{2})</ReleaseDate>') { Fail 'KillerPDF.csproj has no <ReleaseDate>yyyy-MM-dd</ReleaseDate>.' }
$projectDate = $Matches[1]
Write-Host "    KillerPDF $Tag"

# Only the source zip has the version in its name, so links to releases/latest/download never go stale.
$publishDir = Join-Path $PSScriptRoot 'bin\Release\net10.0-windows\publish'
$installerExe = Join-Path $publishDir 'KillerPDF.exe'
$portableExe = Join-Path $publishDir 'KillerPDF-Portable.exe'
$storeExe = Join-Path $publishDir 'KillerPDF-Store.exe'
$linuxDeb = Join-Path $publishDir 'KillerPDF-linux-amd64.deb'
$linuxRpm = Join-Path $publishDir 'KillerPDF-linux-x86_64.rpm'
$linuxTgz = Join-Path $publishDir 'KillerPDF-linux-x86_64.tar.gz'
$linuxAppImage = Join-Path $publishDir 'KillerPDF-x86_64.AppImage'
$androidApk = Join-Path $publishDir 'KillerPDF.apk'
$srcZip = Join-Path $publishDir "KillerPDF-$Version-src.zip"
# Every download and its label on the landing page, in the order SHA256SUMS.txt and the page list them.
$labels = [ordered]@{
    $installerExe = 'Windows installer'
    $portableExe = 'Windows portable'
    $storeExe = 'Windows Store installer'
    $linuxDeb = 'Linux x64 (.deb)'
    $linuxRpm = 'Linux x64 (.rpm)'
    $linuxTgz = 'Linux x64 (.tar.gz)'
    $linuxAppImage = 'Linux x64 AppImage'
    $androidApk = 'Android 10 or newer'
    $srcZip = 'Source code (zip)'
}
$downloads = [string[]]@($labels.Keys)

# ---------------------------------------------------------------------------------------------------------------------
Step 2    # Quick checks
$repo = Assert-ReleaseRepository -Version $Version -FactFiles $factFiles
$engineProject = Join-Path $PSScriptRoot 'engine\KillerPdf.Engine\KillerPdf.Engine.csproj'
[xml]$engineMetadata = Get-Content -LiteralPath $engineProject -Raw
$engineVersion = [string]$engineMetadata.Project.PropertyGroup.Version
if ($engineVersion -ne $Version) { Fail "The engine project says $engineVersion, but KillerPDF.csproj says $Version." }

# A run that stopped after step 8 leaves its docs commit behind. The tests and the rehearsal belong to the commit under it.
$sameSource = @($repo.Commit)
while ((git show -s --format=%s $sameSource[-1]) -ceq "$Tag - docs: update the release facts") {
    $sameSource += (git rev-parse "$($sameSource[-1])^").Trim()
}
$rehearsal = @{ PublishDirectory = $publishDir; Version = $Version; SourceCommit = $sameSource[-1] }
if ($ReuseDryRun) {
    $testResults = Join-Path $publishDir 'release-validation'
    $record = Invoke-Check { Read-ReleaseDryRun @rehearsal }
    Write-Host "    These are the files the signed rehearsal finished at $($record.CompletedUtc) UTC"
} else {
    $testResults = Join-Path $PSScriptRoot 'test-results'
    $testRecord = Join-Path $testResults 'source.json'
    if (-not (Test-Path -LiteralPath $testRecord)) { Fail 'There are no test results. Run .\test.ps1 first.' }
    $tested = Get-Content -Raw -LiteralPath $testRecord | ConvertFrom-Json
    if ($tested.Dirty) { Fail 'test.ps1 ran with uncommitted changes. Commit, then run .\test.ps1 again.' }
    if ($tested.Commit -notin $sameSource) { Fail "test.ps1 ran on $($tested.Commit), but this is $($repo.Commit). Run .\test.ps1 again." }
    if ($tested.Version -ne $expectedAssemblyVersion) { Fail "test.ps1 ran on version $($tested.Version), but this release is $expectedAssemblyVersion. Run .\test.ps1 again." }
    Invoke-Check {
        Assert-ReleaseTestResult (Join-Path $testResults 'engine.trx') 'KillerPdf.Engine.Tests.dll'
        Assert-ReleaseTestResult (Join-Path $testResults 'desktop.trx') 'KillerPDF.Tests.dll'
    }
    Write-Host "    Tests passed on $($tested.Commit.Substring(0, 7)), finished $($tested.Finished)"
}

$packageRepo = Join-Path (Split-Path $PSScriptRoot -Parent) 'killertools-apt'
if (-not $ReuseDryRun) {
    if (-not $SkipSign) { Assert-SimplySign }
    if (-not (Get-Command python -ErrorAction SilentlyContinue)) { Fail 'The Linux build needs Python, and python is not on the PATH.' }
    & python --version
    if ($LASTEXITCODE -ne 0) { Fail 'The Linux build needs Python, and python does not run.' }
    if (-not (Get-Command wsl.exe -ErrorAction SilentlyContinue)) { Fail 'WSL is needed to build the Linux packages.' }
    foreach ($tool in @(
        @{ Name = 'mksquashfs'; Package = 'squashfs-tools' }
        @{ Name = 'dpkg-deb'; Package = 'dpkg' }
        @{ Name = 'objdump'; Package = 'binutils' }
    )) {
        & wsl.exe --exec which $tool.Name
        if ($LASTEXITCODE -ne 0) { Fail "WSL did not find $($tool.Name). The Linux packages need the $($tool.Package) package there." }
    }
    $androidKey = if ($env:KILLER_ANDROID_KEY) { $env:KILLER_ANDROID_KEY } else { [Environment]::GetEnvironmentVariable('KILLER_ANDROID_KEY', 'User') }
    if (-not $androidKey -or -not (Test-Path $androidKey)) { Fail 'KILLER_ANDROID_KEY has to name the Android signing key file.' }
    # The packages go out after the release is public, so the login and the key are checked now.
    Invoke-Check { & (Join-Path $packageRepo 'Test-PublishReady.ps1') } 'packages.killertools.net could not be published: '
}
$storeScript = Join-Path $PSScriptRoot 'store\Submit-StoreRelease.ps1'
$storeArgs = @{ ProductId = 'XPDCHHP2XLG338'; PackageUrl = "https://killerpdf.net/store/$Version/KillerPDF-Store.exe" }
if (-not $SkipStoreSubmission) { Invoke-Check { & $storeScript @storeArgs -PreflightOnly } 'The Microsoft Store is not ready for a submission: ' }

# ---------------------------------------------------------------------------------------------------------------------
Step 3    # Text and package checks
Assert-ReleaseDate -Version $Version -ReleaseDate $projectDate | Out-Null
$notesFile = Join-Path $env:TEMP "KillerPDF-$Version-notes.md"
Save-ReleaseNotes -Version $Version -Path $notesFile
Invoke-Check {
    Assert-ReleaseReadme (Get-Content -Path 'README.md' -Raw)
    Assert-ReleaseStoreListing (Get-Content -Path 'store\KillerPDF-Store-listing.csv' -Raw)
}
Assert-Translations 'Strings'
Assert-LandingTranslations 'pdf-landing'

# The app's report doesn't cover the engine's own packages, and the NuGet workflow would only find those after the release
# is public. The Linux app has packages of its own.
$linuxProject = Join-Path $PSScriptRoot 'Linux\KillerPDF.Linux.csproj'
foreach ($auditProject in @($proj, $engineProject, $linuxProject)) {
    $auditOutput = @(dotnet list $auditProject package --vulnerable --include-transitive 2>&1)
    $auditExitCode = $LASTEXITCODE
    $auditText = ($auditOutput | Out-String).TrimEnd()
    if ($auditText) { Write-Host $auditText }
    if ($auditExitCode -ne 0) { Fail "The package vulnerability check could not run for $auditProject." }
    if ($auditText -match '(?i)has the following vulnerable packages') { Fail "$auditProject has a package with a known vulnerability. Update it first." }
}

# A page can say an old number of languages. That is worth a warning, not a stop. Only sentences about the app's own
# languages or OCR count, because a page also counts other languages.
$languages = @(Get-ChildItem 'Strings' -Filter '*.xaml').Count
$numberWords = @{}
$words = 'one two three four five six seven eight nine ten eleven twelve thirteen fourteen fifteen sixteen seventeen eighteen nineteen' -split ' '
for ($i = 0; $i -lt $words.Count; $i++) { $numberWords[$words[$i]] = $i + 1 }
foreach ($ten in @{ Word = 'twenty'; Value = 20 }, @{ Word = 'thirty'; Value = 30 }) {
    $numberWords[$ten.Word] = $ten.Value
    for ($i = 0; $i -lt 9; $i++) { $numberWords["$($ten.Word)-$($words[$i])"] = $ten.Value + $i + 1 }
}
$claims = 'index', 'help', 'technical', 'about' | ForEach-Object { "pdf-landing\$_.html" }
foreach ($hit in Select-String -Path $claims -Pattern '(?i)\b([\w-]+)\s+(?:languages|locales)\b' -AllMatches) {
    if ($hit.Line -notmatch '(?i)OCR|interface|localiz|locale|translated') { continue }
    foreach ($match in $hit.Matches) {
        $word = $match.Groups[1].Value.ToLowerInvariant()
        $claimed = if ($numberWords.ContainsKey($word)) { $numberWords[$word] } elseif ($word -match '^\d+$') { [int]$word } else { $languages }
        if ($claimed -ne $languages) { Write-Host "WARNING: $($hit.Filename):$($hit.LineNumber) says '$($match.Value)', but $languages languages ship." -ForegroundColor Yellow }
    }
}

# ---------------------------------------------------------------------------------------------------------------------
Step 4    # Building the Windows app
$packageBuild = Join-Path $PSScriptRoot 'build\build-packages.ps1'
if ($ReuseDryRun) {
    Write-Host '    -ReuseDryRun: nothing is built'
} else {
    # From here on this run replaces the files of an earlier rehearsal, so that one can't be reused anymore.
    Reset-ReleaseDryRun -PublishDirectory $publishDir
    $packageBuildArguments = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', $packageBuild)
    if (-not $SkipSign) { $packageBuildArguments += '-RequireSignature' }
    & pwsh @packageBuildArguments
    if ($LASTEXITCODE -ne 0) { Fail 'The package build failed.' }
    foreach ($exe in $portableExe, $installerExe) { if (-not (Test-Path -LiteralPath $exe)) { Fail "The build made no $exe." } }
}

# ---------------------------------------------------------------------------------------------------------------------
Step 5    # Signing and verifying
if ($ReuseDryRun) {
    Write-Host '    -ReuseDryRun: nothing is signed again, and step 6 checks the signatures'
} elseif ($SkipSign) {
    Write-Host '    -SkipSign: the installers are NOT signed. Do not release this build.' -ForegroundColor Red
} else {
    $sign = @{ Url = 'https://killerpdf.net'; CertThumbprint = $CertThumbprint; CertName = $CertName }
    # The packages check their files against hashes, so KillerPDF's own files are signed first and packed again. Other
    # publishers' files keep their own signatures.
    Substep 'The files inside the packages'
    $innerFiles = Invoke-Check {
        foreach ($package in 'portable-package', 'installer-package') {
            Get-FirstPartyPayloadFiles (Join-Path $PSScriptRoot "bin\Release\net10.0-windows\$package\payload")
        }
    }
    foreach ($innerFile in $innerFiles) { Invoke-CodeSign -Path $innerFile -Description 'KillerPDF Application' @sign }
    & pwsh -NoProfile -ExecutionPolicy Bypass -File $packageBuild -RepackOnly -RequireSignature
    if ($LASTEXITCODE -ne 0) { Fail 'Packing the signed files failed.' }

    Substep 'The downloads'
    foreach ($exe in $portableExe, $installerExe) { Invoke-CodeSign -Path $exe -Description 'KillerPDF' @sign }
}

# ---------------------------------------------------------------------------------------------------------------------
Step 6    # Building the other packages
if ($ReuseDryRun) {
    Write-Host '    -ReuseDryRun: nothing is built'
} else {
    # A package of an older run must not stand in for one this run did not make.
    $linuxWork = Join-Path $PSScriptRoot 'bin\Release\linux-x64\package'
    foreach ($old in $linuxWork, $storeExe, $linuxDeb, $linuxRpm, $linuxTgz, $linuxAppImage, $androidApk) {
        if (Test-Path -LiteralPath $old) { Remove-Item -LiteralPath $old -Recurse -Force }
    }

    # The Store installs nothing else first, so this one carries its own .NET runtime. It signs itself.
    Substep 'Microsoft Store installer'
    $storeBuildArguments = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', (Join-Path $PSScriptRoot 'build\build-store.ps1'))
    if ($SkipSign) { $storeBuildArguments += '-SkipSign' }
    elseif ($CertThumbprint) { $storeBuildArguments += @('-CertThumbprint', $CertThumbprint) }
    else { $storeBuildArguments += @('-CertName', $CertName) }
    & pwsh @storeBuildArguments
    if ($LASTEXITCODE -ne 0) { Fail 'The Microsoft Store installer build failed.' }

    # build-appimage.ps1 builds the app and leaves it in the work folder. The other three are packed from the same files.
    Substep 'Linux'
    & pwsh -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'build\build-appimage.ps1') -OutputDir $publishDir -WorkDir $linuxWork
    if ($LASTEXITCODE -ne 0) { Fail 'The AppImage build failed.' }
    & pwsh -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'build\build-deb.ps1') -OutputDir $publishDir -WorkDir $linuxWork -PackOnly
    if ($LASTEXITCODE -ne 0) { Fail 'Packing the .deb, .rpm and .tar.gz failed.' }
    $linuxVersion = [Diagnostics.FileVersionInfo]::GetVersionInfo((Join-Path $linuxWork 'AppDir\usr\lib\killerpdf\KillerPDF.dll')).FileVersion
    if ($linuxVersion -ne $expectedAssemblyVersion) { Fail "The Linux packages hold version $linuxVersion, not $expectedAssemblyVersion." }

    # Signed with the Killer Tools Android key. It asks for the key's password unless KILLER_ANDROID_KEY_PASS is set.
    Substep 'Android'
    Invoke-Check { & (Join-Path $PSScriptRoot 'build\package-android.ps1') -Version $Version -OutputDir $publishDir }

    foreach ($made in $storeExe, $linuxDeb, $linuxRpm, $linuxTgz, $linuxAppImage, $androidApk) {
        if (-not (Test-Path -LiteralPath $made)) { Fail "The build made no $made." }
    }
}
Substep 'Testing the finished installers'
Invoke-Check {
    Test-ReleaseArtifacts -InstallerPath $installerExe -PortablePath $portableExe -StorePath $storeExe `
        -ExpectedVersion $expectedAssemblyVersion -RequireValidSignature (-not $SkipSign) -SkipStartupChecks ([bool]$ReuseDryRun)
}

# ---------------------------------------------------------------------------------------------------------------------
Step 7    # Source zip and checksums
$sumsFile = Join-Path $publishDir 'SHA256SUMS.txt'
if ($ReuseDryRun) {
    Invoke-Check { Assert-ReleaseChecksums $sumsFile $Version $downloads }
    Assert-PackageSignature "$sumsFile.sig" $sumsFile '4E56189FB92F45E209477D2434EB09426BAF83A0' 'SHA256SUMS.txt.sig is not the package key''s signature of SHA256SUMS.txt. Run a full signed -DryRun again.'
    Write-Host '    SHA256SUMS.txt matches the files and is signed with the package key' -ForegroundColor Green
    $sums = @($sumsFile, "$sumsFile.sig")
} else {
    # The landing site is left out: it isn't app source, and the exes' own hashes on it can't be right inside the source
    # they are built from.
    Save-SourceZip -Name 'KillerPDF' -Version $Version -Commit $repo.Commit -Path $srcZip -Exclude 'pdf-landing'
    $sumsLines = [string[]]@(Get-ReleaseChecksumLines $Version $downloads)
    [IO.File]::WriteAllLines($sumsFile, $sumsLines, [Text.UTF8Encoding]::new($false))
    Write-Host "    $($sumsLines -join "`n    ")"
    $sums = @(Save-SumsSignature $sumsFile -SkipSign:$SkipSign)
}
$assets = $downloads + $sums

# ---------------------------------------------------------------------------------------------------------------------
Step 8    # README and landing page facts
$pages = [ordered]@{}
foreach ($page in $factFiles) { $pages[$page] = [IO.File]::ReadAllText((Join-Path $PSScriptRoot $page)) }
$pages['README.md'] = Edit-SiteFact $pages['README.md'] 'releases/download/v[0-9]+\.[0-9]+\.[0-9]+/KillerPDF-[0-9]+\.[0-9]+\.[0-9]+-src\.zip' `
    "releases/download/$Tag/KillerPDF-$Version-src.zip" 'the source link in README.md'

# The list between the two markers is written whole, so a download that comes or goes never leaves an old row behind.
$sumRows = @(foreach ($file in $downloads) {
    $hash = (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash.ToLowerInvariant()
    $size = [string]::Format([cultureinfo]::InvariantCulture, '{0:N2} MB', ((Get-Item -LiteralPath $file).Length / 1MB))
    '<div class="sum"><span class="sum-file">' + (Split-Path $file -Leaf) + '</span><span class="sum-meta">' + $labels[$file] + ', ' + $size +
        '</span><span class="v hash">' + $hash.Substring(0, 32) + '<br>' + $hash.Substring(32, 32) + '</span></div>'
}) -join "`n"
$index = 'pdf-landing/index.html'
$pages[$index] = Edit-SiteFact $pages[$index] '(?s)(<!-- sums: release\.ps1 writes this list -->\r?\n).*?(\r?\n<!-- /sums -->)' ('${1}' + $sumRows.Replace('$', '$$') + '${2}') 'the checksums list in index.html'
$pages[$index] = Edit-SiteFact $pages[$index] '(<p class="sums-ver">)KillerPDF v[0-9]+\.[0-9]+\.[0-9]+' ('${1}' + "KillerPDF $Tag") 'the checksums version in index.html'
$pages[$index] = Edit-SiteFact $pages[$index] '(<span class="k"[^>]*>version</span>&nbsp;<span class="v">)KillerPDF v[0-9]+\.[0-9]+\.[0-9]+' ('${1}' + "KillerPDF $Tag") 'the version in index.html'
$pages[$index] = Edit-SiteFact $pages[$index] '(<span class="k"[^>]*>released</span>&nbsp;<span class="v">)[0-9]{4}-[0-9]{2}-[0-9]{2}' ('${1}' + $projectDate) 'the release date in index.html'

# The footer has the version on every page, and in the translated texts with its quotes escaped. The engine's numbers are
# loaded with the version in their address, so a browser doesn't keep showing the old ones.
foreach ($page in $factFiles) {
    $pages[$page] = $pages[$page] -replace '(id=\\?"verEgg\\?"[^>]*>)v[0-9]+\.[0-9]+\.[0-9]+', ('${1}' + $Tag) `
        -replace '(engine-site-facts\.js\?v=)[^"]+', ('${1}' + $Version)
}
# With -DryRun the engine script prints its line instead of writing it, so the line is committed with the rest here.
$engineFacts = Invoke-Check { & (Join-Path $PSScriptRoot 'build\Update-EngineSiteFacts.ps1') -TrxPath (Join-Path $testResults 'engine.trx') -DryRun 6>&1 }
$engineFile = 'pdf-landing/engine/engine-site-facts.js'
$pages[$engineFile] = Edit-SiteFact $pages[$engineFile] 'window\.KPDF_ENGINE_FACTS = [^\r\n]+' "$engineFacts".Trim() 'the engine numbers in engine-site-facts.js'
$commit = Save-ReleaseFacts -Version $Version -Commit $repo.Commit -Pages $pages -DryRun:$DryRun

# ---------------------------------------------------------------------------------------------------------------------
Step 9    # Last stop before publishing
if ($DryRun -and -not $ReuseDryRun) {
    if ((git rev-parse HEAD).Trim() -ne $repo.Commit -or (git status --porcelain)) { Fail 'The source changed during the rehearsal. Commit it, then run the full -DryRun again.' }
    Invoke-Check {
        Copy-Item -LiteralPath (Join-Path $testResults 'engine.trx'), (Join-Path $testResults 'desktop.trx') -Destination ([IO.Directory]::CreateDirectory((Join-Path $publishDir 'release-validation')).FullName)
        Save-ReleaseDryRun @rehearsal -Signed (-not $SkipSign)
    }
    if (-not $SkipSign) { Write-Host '    .\release.ps1 -ReuseDryRun can publish these exact files as long as nothing is committed or built again' }
}
Stop-Rehearsal -Name 'KillerPDF' -Version $Version -Assets $assets -DryRun:$DryRun

# ---------------------------------------------------------------------------------------------------------------------
Step 10    # Pushing the commits and the tag
# Another build may have replaced the rehearsal's files since step 2.
if ($ReuseDryRun) { Invoke-Check { Read-ReleaseDryRun @rehearsal | Out-Null } }
# The WinGet workflow starts by itself once the release is out, and it needs this fork up to date.
gh api --method POST repos/SteveTheKiller/winget-pkgs/merge-upstream -f branch=master
if ($LASTEXITCODE -ne 0) { Fail 'The WinGet fork could not be brought up to date. Nothing is pushed or published yet, so release.ps1 can run again.' }
Publish-Commits -Name 'KillerPDF' -Version $Version -Branch $repo.Branch -Commit $commit

# ---------------------------------------------------------------------------------------------------------------------
Step 11    # Creating the GitHub release
New-GitHubRelease -Name 'KillerPDF' -Version $Version -NotesFile $notesFile -Assets $assets

# ---------------------------------------------------------------------------------------------------------------------
Step 12    # Adding the Linux packages to packages.killertools.net
$publishPackages = Join-Path $packageRepo 'Publish-Release.ps1'
Invoke-AfterRelease -What 'packages.killertools.net' -Retry "& '$publishPackages' -Repo KillerPDF -Tag $Tag -Deb '$linuxDeb' -Rpm '$linuxRpm'" -Action {
    & $publishPackages -Repo KillerPDF -Tag $Tag -Deb $linuxDeb -Rpm $linuxRpm
}

# ---------------------------------------------------------------------------------------------------------------------
Step 13    # Refreshing thekiller.net
Update-TheKillerSite

# ---------------------------------------------------------------------------------------------------------------------
Step 14    # Submitting to the Microsoft Store
# The Store downloads the installer from killerpdf.net/store, which serves it from the GitHub release.
$storeCommand = "& '$storeScript' -ProductId $($storeArgs.ProductId) -PackageUrl $($storeArgs.PackageUrl)"
$byHand = @("Upload the landing page to Cloudflare Pages:  $PSScriptRoot\pdf-landing")
if ($SkipStoreSubmission) {
    Write-Host '    -SkipStoreSubmission: nothing was submitted'
    $byHand = @("The Microsoft Store submission:  $storeCommand") + $byHand
} else {
    Invoke-AfterRelease -What 'The Microsoft Store submission' -Retry $storeCommand -Action { & $storeScript @storeArgs }
}

# ---------------------------------------------------------------------------------------------------------------------
Step 15    # What is live, and what is left
Show-ReleaseResult -Name 'KillerPDF' -Version $Version -Url "https://github.com/SteveTheKiller/KillerPDF/releases/tag/$Tag" `
    -Live 'WinGet, Chocolatey and NuGet started by themselves on GitHub. A failure shows on the Actions tab.' -ByHand $byHand

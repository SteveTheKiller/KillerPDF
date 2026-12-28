# ReleaseSteps.ps1 - the parts of a release that are the same in every Killer app. Needs PowerShell 7.
#
# KillerUI build/kit/ReleaseSteps.ps1 is the source, and every app carries an identical copy. Change it there, run
# tests/Test-ReleaseSteps.ps1, then sync the copies.
#
# Each app's release.ps1 loads this file and still decides what it builds, packs and lists:
#
#   . (Join-Path $PSScriptRoot 'build\kit\ReleaseSteps.ps1')
#   Step 1
#
# Steps 1 to 9 change nothing outside this PC. Publishing starts at step 10.

# --- Messages ---

$ReleaseStepNames = @(
    'Reading the version and options'
    'Quick checks'
    'Text and package checks'
    'Building the Windows app'
    'Signing and verifying'
    'Building the other packages'
    'Source zip and checksums'
    'README and landing page facts'
    'Last stop before publishing'
    'Pushing the commits and the tag'
    'Creating the GitHub release'
    'Adding the Linux packages to packages.killertools.net'
    'Refreshing thekiller.net'
    'Submitting to the Microsoft Store'
    'What is live, and what is left'
)
$script:ReleaseStep = 0

function Fail([string]$Message) {
    Write-Host "ERROR: $Message" -ForegroundColor Red
    exit 1
}

# Prints a step's number and name. An app leaves out a step it has nothing for, but never changes the order.
function Step([int]$Number) {
    if ($Number -le $script:ReleaseStep -or $Number -gt $ReleaseStepNames.Count) {
        Fail "Step $Number can't come after step $script:ReleaseStep. The order in release.ps1 is wrong."
    }
    $script:ReleaseStep = $Number
    Write-Host ''
    Write-Host "==> $Number. $($ReleaseStepNames[$Number - 1])" -ForegroundColor Cyan
}

# One part of a step.
function Substep([string]$Message) { Write-Host "  > $Message" -ForegroundColor Cyan }

# Runs a tool without showing what it prints, and shows all of it when the tool fails. It only hides text: the caller
# still has to check $LASTEXITCODE, and an exception still reaches it. A Fail inside Tool would be hidden too, so keep it
# outside. With Warnings, a run that went well still shows its warnings.
$script:ReleaseWarnings = [System.Collections.Generic.HashSet[string]]::new()
function Invoke-Quiet([scriptblock]$Tool, [switch]$Warnings) {
    $printed = [System.Collections.Generic.List[string]]::new()
    $finished = $false
    $global:LASTEXITCODE = 0
    try {
        & $Tool *>&1 | ForEach-Object {
            $printed.Add($(if ($_ -is [Management.Automation.ErrorRecord]) { $_.Exception.Message } elseif ($_ -is [Management.Automation.WarningRecord]) { "WARNING: $_" } else { "$_" }))
        }
        $finished = $true
    } finally {
        if (-not $finished -or $LASTEXITCODE -ne 0) { foreach ($line in $printed) { Write-Host $line } }
        elseif ($Warnings) {
            # A build repeats a warning for every project it passes through, so each one is shown once, without the project.
            foreach ($line in $printed) {
                if ($line -notmatch '(^|:)\s*warning(\s+[A-Z]+[0-9]+)?\s*:') { continue }
                $text = ($line -replace '\s*\[[^\[\]]+\.(\w*proj|slnx?)\b[^\[\]]*\]\s*$').Replace("$($PWD.Path)\", '').Trim()
                if ($script:ReleaseWarnings.Add($text)) { Write-Host "    $text" -ForegroundColor Yellow }
            }
        }
    }
}

# --- Step 1: options ---

function Assert-ReleaseOptions([switch]$DryRun, [switch]$SkipSign) {
    if ($SkipSign -and -not $DryRun) { Fail '-SkipSign needs -DryRun, because an unsigned build must never be published.' }
    if ($DryRun) { Write-Host '    Rehearsal: it stops at step 9 and changes nothing on GitHub or in the repository' }
    if ($SkipSign) { Write-Host '    Unsigned: this build is for checking only' -ForegroundColor Yellow }
}

# --- Step 2: quick checks ---

# origin/HEAD can go stale and keep naming a branch that was renamed, so a name only counts when GitHub still has it.
function Get-DefaultBranch {
    $remoteHeads = @(git ls-remote --heads origin 2>$null) |
        ForEach-Object { ($_ -split '\s+')[-1] -replace '^refs/heads/', '' }
    if (-not $remoteHeads) { return $null }
    $candidates = @()
    $originHead = git symbolic-ref --quiet refs/remotes/origin/HEAD 2>$null
    if ($originHead) { $candidates += (($originHead -replace '^refs/remotes/origin/', '').Trim()) }
    foreach ($name in 'main', 'master') { if ($candidates -notcontains $name) { $candidates += $name } }
    foreach ($name in $candidates) { if ($remoteHeads -contains $name) { return $name } }
    return $null
}

# Nothing uncommitted, on the default branch, the same as GitHub, and the tag still free. Returns the branch and the
# commit being released. A run that failed after step 8 leaves its own docs commit here, and a rerun accepts it: the
# subject has to be the one Save-ReleaseFacts writes, and it may only touch FactFiles.
$script:ReleaseSource = ''    # The commit under that docs commit, for Assert-TestPass.
function Assert-ReleaseRepository([string]$Version, [string[]]$FactFiles) {
    $Tag = "v$Version"
    $defaultBranch = Get-DefaultBranch
    if (-not $defaultBranch) { Fail 'Could not read the default branch from origin.' }
    $branch = (git rev-parse --abbrev-ref HEAD).Trim()
    if ($branch -ne $defaultBranch) { Fail "On branch '$branch', expected $defaultBranch." }

    $dirty = @(git status --porcelain)
    if ($LASTEXITCODE -ne 0) { Fail 'Git could not read the working tree.' }
    if ($dirty.Count) { Fail "The working tree is not clean. Commit these first:`n$($dirty -join "`n")" }

    git fetch origin $defaultBranch --quiet
    if ($LASTEXITCODE -ne 0) { Fail "Could not fetch $defaultBranch from origin." }
    $github = "refs/remotes/origin/$defaultBranch"
    $behind = @(git rev-list "HEAD..$github")
    if ($LASTEXITCODE -ne 0) { Fail "Could not compare $defaultBranch with origin." }
    if ($behind.Count) { Fail "GitHub has $($behind.Count) commit(s) that aren't here. Pull first." }
    $ahead = @(git rev-list "$github..HEAD")
    if ($LASTEXITCODE -ne 0) { Fail "Could not compare $defaultBranch with origin." }
    $unknown = @(foreach ($commit in $ahead) {
        $subject = [string](git show -s --format=%s $commit)
        $files = @(git show --format= --name-only --no-renames $commit)
        $other = @($files | Where-Object { $_ -cnotin $FactFiles })
        if ($subject -cne "v${Version} - docs: update the release facts" -or $other.Count) { "$($commit.Substring(0, 7)) $subject" }
    })
    if ($unknown.Count) { Fail "These commits aren't on GitHub yet. Push first:`n$($unknown -join "`n")" }
    if ($ahead.Count) {
        Write-Host "    An earlier run's docs commit is still here and goes out with this release."
        $script:ReleaseSource = (git rev-parse $github).Trim()
    }

    if (git tag --list $Tag) { Fail "Tag $Tag already exists." }
    $remoteTag = git ls-remote --tags origin "refs/tags/$Tag"
    if ($LASTEXITCODE -ne 0) { Fail 'Could not read the tags on GitHub.' }
    if ($remoteTag) { Fail "Tag $Tag already exists on GitHub." }

    $commit = (git rev-parse HEAD).Trim()
    Write-Host "    $defaultBranch is clean and on GitHub at $($commit.Substring(0, 7)), and $Tag is free"
    return [pscustomobject]@{ Branch = $defaultBranch; Commit = $commit }
}

# Reads the result test.ps1 saved in the .git folder. It runs nothing and changes nothing. Docs changed after the tests
# are fine, and test.ps1's own $docs line says which files are docs. Helper is the app's docs-only-tests.ps1, which
# wrote the record. HowToTest says where this app's tests run.
# This only reports. A missing, failed or older test run is a yellow note and never stops a release.
function Assert-TestPass([string]$Repository, [string]$Helper, [string]$HowToTest) {
    function Fail([string]$Message) { throw $Message }
    try { Show-TestPass $Repository $Helper $HowToTest }
    catch { Write-Host "    NOTE: $($_.Exception.Message)`n    The release goes on." -ForegroundColor Yellow }
}

function Show-TestPass([string]$Repository, [string]$Helper, [string]$HowToTest) {
    . $Helper
    $testScript = Join-Path $Repository 'test.ps1'
    $ast = [Management.Automation.Language.Parser]::ParseFile($testScript, [ref]$null, [ref]$null)
    $docs = @($ast.FindAll({ param($node)
        $node -is [Management.Automation.Language.AssignmentStatementAst] -and $node.Left.Extent.Text -eq '$docs' -and
        $node.Right -is [Management.Automation.Language.CommandExpressionAst] -and
        $node.Right.Expression -is [Management.Automation.Language.StringConstantExpressionAst] }, $true))
    if ($docs.Count -ne 1) { Fail "test.ps1 has no single `$docs line, so the saved test result can't be read." }

    $record = [string](git -C $Repository rev-parse --git-path killer-test-pass)
    if ($LASTEXITCODE -ne 0) { Fail 'Git could not say where the test result is saved.' }
    $record = [IO.Path]::GetFullPath([IO.Path]::Combine($Repository, $record))
    $tested = if ([IO.File]::Exists($record)) { [IO.File]::ReadAllText($record).Trim() } else { '' }
    if ($tested -cnotmatch '^[0-9a-f]{40}$') { Fail "There is no saved test result, so nothing shows the tests passed. $HowToTest" }
    $short = $tested.Substring(0, 7)
    git -C $Repository merge-base --is-ancestor $tested HEAD 2>$null
    if ($LASTEXITCODE -ne 0) { Fail "The tests passed on $short, which is not part of this branch. $HowToTest" }
    $changed = @(Get-ChangeSince $Repository $tested)
    $code = @($changed | Where-Object { -not (Test-DocsOnlyPath $_ $docs[0].Right.Expression.Value) })
    if ($code.Count -and $script:ReleaseSource) {
        # An app's tests can read a page the release rewrites. A page that only an earlier run's docs commit changed is no
        # reason to test again, because that run was released from the same tested files.
        $facts = @(git -C $Repository diff --name-only --no-renames $script:ReleaseSource HEAD)
        if ($LASTEXITCODE -ne 0) { Fail "Git could not read the earlier run's docs commit." }
        $before = @(git -C $Repository diff --name-only --no-renames $tested $script:ReleaseSource)
        if ($LASTEXITCODE -ne 0) { Fail 'Git could not compare the tested files.' }
        $code = @($code | Where-Object { $_ -cnotin $facts -or $_ -cin $before })
    }
    if ($code.Count) {
        Fail "$($code.Count) file(s) changed after the tests passed on ${short}:`n$(($code | Select-Object -First 10) -join "`n")`n$HowToTest"
    }
    Write-Host "    Tests passed on $short$(if ($changed.Count) { ', and only docs changed since' })"
}

function Assert-SimplySign {
    if (-not (Get-Process -Name 'SimplySignDesktop' -ErrorAction SilentlyContinue)) {
        Fail 'SimplySign Desktop is not running. Start it, wait for Connected, then run the release again.'
    }
    Write-Host '    SimplySign Desktop is running'
}

# --- Step 3: text and package checks ---

# The version's CHANGELOG.md section has to be dated, with the same date the About card shows. Returns the date.
function Assert-ReleaseDate([string]$Version, [string]$ReleaseDate) {
    $changelog = Get-Content -Path 'CHANGELOG.md' -Raw
    $section = '(?m)^## \[' + [regex]::Escape($Version) + '\]'
    if ($changelog -notmatch $section) { Fail "CHANGELOG.md has no [$Version] section." }
    if ($changelog -match "$section - Unreleased") { Fail "CHANGELOG.md still says [$Version] is Unreleased." }
    if ($changelog -notmatch "$section - ([0-9]{4}-[0-9]{2}-[0-9]{2})") { Fail "CHANGELOG.md gives [$Version] no yyyy-MM-dd date." }
    $date = $Matches[1]
    if ($ReleaseDate -ne $date) { Fail "The project's <ReleaseDate> is $ReleaseDate, but CHANGELOG.md dates [$Version] $date. They have to match." }
    Write-Host "    Release date $date"
    return $date
}

# Writes the version's CHANGELOG.md section to a file for the GitHub release. Extra is what the app adds under it.
function Save-ReleaseNotes([string]$Version, [string]$Path, [string[]]$Extra = @()) {
    $notes = [System.Collections.Generic.List[string]]::new()
    $inSection = $false
    foreach ($line in Get-Content -Path 'CHANGELOG.md') {
        if ($line -match "^## \[$([regex]::Escape($Version))\]") { $inSection = $true; continue }
        if ($inSection -and $line -match '^## \[') { break }
        if ($inSection) { $notes.Add($line) }
    }
    if (-not ($notes -join '').Trim()) { Fail "CHANGELOG.md has nothing under [$Version]." }
    foreach ($line in $Extra) { $notes.Add($line) }
    Set-Content -Path $Path -Value ($notes -join "`r`n")
    Write-Host "    Release notes: $($notes.Count) lines from CHANGELOG.md"
}

# Every language needs the same keys as English, none of them empty, with the same placeholders. A translation can load
# fine and still crash the app when string.Format gets a value it dropped or renumbered.
function Assert-Translations([string]$Folder) {
    function Read-StringMap([string]$Path) {
        [xml]$document = Get-Content -LiteralPath $Path -Raw
        $map = @{}
        foreach ($node in $document.DocumentElement.ChildNodes) {
            if ($node.NodeType -ne [Xml.XmlNodeType]::Element) { continue }
            $key = $node.GetAttribute('Key', 'http://schemas.microsoft.com/winfx/2006/xaml')
            if ($key) { $map[$key] = [string]$node.InnerText }
        }
        return $map
    }
    function Get-Placeholders([string]$Text) {
        (@([regex]::Matches($Text, '\{\d+(?::[^}]*)?\}') | ForEach-Object Value) | Sort-Object) -join '|'
    }
    $englishFile = Join-Path $Folder 'en-US.xaml'
    if (-not (Test-Path $englishFile)) { Fail "There is no $englishFile to compare the translations with." }
    $english = Read-StringMap $englishFile
    if (-not $english.Count) { Fail "$englishFile has no texts in it." }
    $files = @(Get-ChildItem $Folder -Filter '*.xaml')
    foreach ($file in $files) {
        if ($file.Name -eq 'en-US.xaml') { continue }
        $localized = Read-StringMap $file.FullName
        # Plain loops, because a pipeline over every text in every language takes several seconds.
        $missing = @(foreach ($key in $english.Keys) { if (-not $localized.ContainsKey($key)) { $key } })
        $extra = @(foreach ($key in $localized.Keys) { if (-not $english.ContainsKey($key)) { $key } })
        $empty = @(foreach ($key in $localized.Keys) { if ([string]::IsNullOrWhiteSpace($localized[$key])) { $key } })
        $placeholders = @(foreach ($key in $english.Keys) {
            if (-not $localized.ContainsKey($key) -or -not ($english[$key] + $localized[$key]).Contains('{')) { continue }
            if ((Get-Placeholders $english[$key]) -ne (Get-Placeholders $localized[$key])) { $key }
        })
        if ($missing.Count -or $extra.Count -or $empty.Count -or $placeholders.Count) {
            $keys = @(@($missing) + @($extra) + @($empty) + @($placeholders) | Select-Object -Unique -First 10) -join ', '
            Fail "$($file.Name) is not complete: missing=$($missing.Count), extra=$($extra.Count), empty=$($empty.Count), placeholders=$($placeholders.Count) ($keys)"
        }
    }
    Write-Host "    Translations: $($english.Count) keys in $($files.Count) languages"
}

# No en or em dashes in any tracked file, translations included. Exclude is a data file from someone else.
function Assert-NoLongDashes([string]$Exclude) {
    $paths = @('.') + @(if ($Exclude) { ":(exclude)$Exclude" })
    $found = @(git grep -n -I -P '[\x{2013}\x{2014}]' -- @paths)
    if ($LASTEXITCODE -gt 1) { Fail 'Git could not search the files for en and em dashes.' }
    if ($found.Count) {
        # Only the places, because a terminal can't always show the text itself.
        Write-Host (($found | ForEach-Object { ($_ -split ':', 3)[0..1] -join ':' }) -join "`n")
        Fail "$($found.Count) line(s) have an en or em dash. Rewrite them."
    }
    Write-Host '    Punctuation: no en or em dashes'
}

# --- Step 5: signing and verifying ---

# PATH first, then the Windows SDK's own folder. A build that signs files inside its own package asks for it too.
function Get-SignTool {
    $signtool = Get-Command signtool -ErrorAction SilentlyContinue | Select-Object -First 1 -ExpandProperty Source
    if (-not $signtool) {
        $kitBase = "${env:ProgramFiles(x86)}\Windows Kits\10\bin"
        if (-not (Test-Path $kitBase)) { $kitBase = 'C:\Program Files (x86)\Windows Kits\10\bin' }
        if (Test-Path $kitBase) {
            $signtool = Get-ChildItem "$kitBase\*\x64\signtool.exe" -Recurse -ErrorAction SilentlyContinue |
                Sort-Object FullName -Descending | Select-Object -First 1 -ExpandProperty FullName
        }
    }
    if (-not $signtool) { Fail 'signtool.exe not found. Install the Windows SDK.' }
    return $signtool
}

# Signs one file with the Certum certificate, trying the timestamp servers in order, then stops unless Windows trusts
# the result. A thumbprint picks the certificate when there is one, its name otherwise.
function Invoke-CodeSign([string]$Path, [string]$Description, [string]$Url, [string]$CertThumbprint, [string]$CertName) {
    $file = Split-Path $Path -Leaf
    $signtool = Get-SignTool
    $certArgs = if ($CertThumbprint) { @('/sha1', $CertThumbprint) } else { @('/n', $CertName) }
    $signed = $false
    foreach ($tsa in 'http://timestamp.digicert.com', 'http://timestamp.sectigo.com', 'http://ts.ssl.com') {
        Invoke-Quiet { & $signtool sign /fd sha256 /tr $tsa /td sha256 @certArgs /d $Description /du $Url /v $Path }
        if ($LASTEXITCODE -eq 0) { $signed = $true; break }
        Write-Host "    $tsa failed (exit $LASTEXITCODE), trying the next one" -ForegroundColor Yellow
        Start-Sleep -Seconds 3
    }
    if (-not $signed) { Fail "Signing $file failed with every timestamp server. Is SimplySign Desktop connected?" }

    Invoke-Quiet { & $signtool verify /pa /v $Path }
    if ($LASTEXITCODE -ne 0) { Fail "Windows does not trust the signature on $file. DO NOT RELEASE." }
    Write-Host "    $file is signed, timestamped and verified" -ForegroundColor Green
}

# --- Step 7: source zip and checksums ---

# The source as committed, in one top folder. Exclude is the landing site, which isn't app source.
function Save-SourceZip([string]$Name, [string]$Version, [string]$Commit, [string]$Path, [string]$Exclude) {
    Remove-Item -LiteralPath $Path -ErrorAction SilentlyContinue
    git archive --format=zip --prefix="$Name-$Version/" -o $Path $Commit -- . ":(exclude)$Exclude"
    if ($LASTEXITCODE -ne 0 -or -not (Test-Path $Path)) { Fail 'The source zip could not be made.' }
    Write-Host "    $(Split-Path $Path -Leaf) holds the source of $($Commit.Substring(0, 7))"
}

function ConvertTo-WslPath([string]$Path) {
    $full = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Path)
    '/mnt/' + $full.Substring(0, 1).ToLowerInvariant() + $full.Substring(2).Replace('\', '/')
}

# A good signature from any key in WSL's keyring is not enough. gpg's VALIDSIG line ends with the signing key's primary
# fingerprint, and that has to be the package key's.
function Assert-PackageSignature([string]$Signature, [string]$Data, [string]$Key, [string]$Failure) {
    $status = & wsl.exe --exec gpg --batch --status-fd 1 --verify (ConvertTo-WslPath $Signature) (ConvertTo-WslPath $Data) 2> $null
    $verified = $LASTEXITCODE -eq 0
    $signer = @($status | Where-Object { $_ -match '^\[GNUPG:\] VALIDSIG ' } | ForEach-Object { ($_ -split ' ')[-1] })
    if (-not $verified -or $signer.Count -ne 1 -or $signer[0] -ne $Key) { Fail $Failure }
}

# Signs SHA256SUMS.txt with the package key, the one that signs packages.killertools.net, and returns the files to
# upload. A Linux AppImage update takes only a binary detached signature with SHA-512 (Linux/Kit/ReleaseSignature.cs), so
# there is no --armor and the digest is named. The passphrase is the generic Credential Manager entry
# KillerTools.PackageSigningPassphrase. It reaches WSL's gpg on stdin, never on a command line or in the environment.
function Save-SumsSignature([string]$SumsFile, [switch]$SkipSign) {
    $packageKey = '4E56189FB92F45E209477D2434EB09426BAF83A0'
    $sigFile = "$SumsFile.sig"
    Remove-Item -LiteralPath $sigFile -ErrorAction SilentlyContinue
    if ($SkipSign) {
        # The missing signature must not be named in the upload.
        Write-Host '    -SkipSign: SHA256SUMS.txt is not signed with the package key' -ForegroundColor Yellow
        return @($SumsFile)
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
    $passphrase = [KillerTools.PackageSecret]::Read('KillerTools.PackageSigningPassphrase')
    if (-not $passphrase) { Fail 'The package key''s passphrase is not in Credential Manager as KillerTools.PackageSigningPassphrase.' }
    try {
        $passphrase | & wsl.exe --exec gpg --batch --yes --pinentry-mode loopback --passphrase-fd 0 --digest-algo SHA512 `
            --local-user $packageKey --detach-sign --output (ConvertTo-WslPath $sigFile) (ConvertTo-WslPath $SumsFile)
    } finally { $passphrase = $null }
    if ($LASTEXITCODE -ne 0 -or -not (Test-Path $sigFile)) { Fail 'Signing SHA256SUMS.txt with the package key failed.' }
    Assert-PackageSignature $sigFile $SumsFile $packageKey 'The new SHA256SUMS.txt.sig is not the package key''s signature.'
    Write-Host '    SHA256SUMS.txt is signed with the package key' -ForegroundColor Green
    return @($SumsFile, $sigFile)
}

# --- Step 8: README and landing page facts ---

# A find and replace that refuses to do nothing. A plain -replace whose pattern no longer matches leaves the page as it
# was, and the release ships with an old size or version on the site.
function Edit-SiteFact([string]$Text, [string]$Pattern, [string]$Replacement, [string]$What) {
    if ($Text -notmatch $Pattern) { Fail "Could not find $What. The page changed, so update the pattern in release.ps1." }
    return ($Text -replace $Pattern, $Replacement)
}

# Writes the pages and commits them on this PC. Step 10 pushes that commit together with the tag. Pages maps each path,
# as Git spells it, to its whole new text. A rehearsal prints the changes instead and touches nothing. Returns the
# commit to tag.
function Save-ReleaseFacts([string]$Version, [string]$Commit, [System.Collections.IDictionary]$Pages, [switch]$DryRun) {
    # Another thread may have committed here or edited a page while the packages were building.
    if ((git rev-parse HEAD).Trim() -ne $Commit) { Fail 'A commit was added while this was building, so the packages are older than the source. Run it again.' }
    $edited = @(git status --porcelain -- @($Pages.Keys))
    if ($LASTEXITCODE -ne 0) { Fail 'Git could not read the working tree.' }
    if ($edited.Count) { Fail "These pages were edited while this was building:`n$($edited -join "`n")" }

    $siteCommitFiles = @()
    foreach ($page in $Pages.Keys) {
        $path = Join-Path $PWD.Path $page
        $old = [IO.File]::ReadAllText($path)
        if ($old -ceq $Pages[$page]) { continue }
        $siteCommitFiles += $page
        Write-Host "    $page"
        if ($DryRun) {
            $oldLines = @($old -split '\r?\n')
            $newLines = @($Pages[$page] -split '\r?\n')
            $known = [System.Collections.Generic.HashSet[string]]::new([string[]]$oldLines)    # The translated page has thousands of lines.
            for ($i = 0; $i -lt $newLines.Count; $i++) {
                $line = $newLines[$i]
                if ($known.Contains($line)) { continue }
                # A page can hold very long lines, so show the part around the change.
                $before = if ($i -lt $oldLines.Count) { $oldLines[$i] } else { '' }
                $at = 0
                while ($at -lt $line.Length -and $at -lt $before.Length -and $line[$at] -ceq $before[$at]) { $at++ }
                $from = [Math]::Max(0, $at - 50)
                Write-Host "      $($line.Substring($from, [Math]::Min(120, $line.Length - $from)).Trim())" -ForegroundColor DarkGray
            }
            continue
        }
        $bytes = [IO.File]::ReadAllBytes($path)
        $bom = $bytes.Length -ge 3 -and $bytes[0] -eq 0xEF -and $bytes[1] -eq 0xBB -and $bytes[2] -eq 0xBF
        [IO.File]::WriteAllText($path, $Pages[$page], [Text.UTF8Encoding]::new($bom))
    }
    if (-not $siteCommitFiles.Count) { Write-Host '    Everything is already current'; return $Commit }
    if ($DryRun) { Write-Host '    Rehearsal: nothing was written'; return $Commit }

    # Git warns here about line endings it is about to change, which means nothing for these pages.
    $said = git add -- @siteCommitFiles 2>&1
    if ($LASTEXITCODE -ne 0) { Fail "Could not stage the release facts.`n$($said -join "`n")" }
    $said = git commit --only @siteCommitFiles -m "v${Version} - docs: update the release facts" --quiet 2>&1
    if ($LASTEXITCODE -ne 0) { Fail "Could not commit the release facts.`n$($said -join "`n")" }
    $new = (git rev-parse HEAD).Trim()
    Write-Host "    Committed here as $($new.Substring(0, 7)). Nothing is pushed yet."
    return $new
}

# --- Step 9: last stop before publishing ---

# Lists what goes on the release. A rehearsal ends here.
function Stop-Rehearsal([string]$Name, [string]$Version, [string[]]$Assets, [switch]$DryRun) {
    Write-Host "    $Name v$Version goes out with:"
    foreach ($asset in $Assets) {
        if (-not (Test-Path -LiteralPath $asset)) { Fail "This file is missing: $asset" }
        Write-Host ('      {0,9:N1} MB  {1}' -f ((Get-Item -LiteralPath $asset).Length / 1MB), (Split-Path $asset -Leaf))
    }
    if (-not $DryRun) { return }
    Write-Host '    Rehearsal finished. Nothing was committed, pushed or published.' -ForegroundColor Green
    exit 0
}

# --- Step 10: pushing the commits and the tag ---

# Tags the released commit and pushes it with its branch, both or neither. Only that commit goes up, so work someone
# committed here in the meantime stays here.
function Publish-Commits([string]$Name, [string]$Version, [string]$Branch, [string]$Commit) {
    $Tag = "v$Version"
    git tag -a $Tag $Commit -m "$Name $Tag"
    if ($LASTEXITCODE -ne 0) { Fail "Could not create the tag $Tag. Nothing was pushed or published." }
    Invoke-Quiet { git push --atomic origin "${Commit}:refs/heads/$Branch" "refs/tags/$Tag" }
    if ($LASTEXITCODE -eq 0) { Write-Host "    $Branch and $Tag are on GitHub"; return }

    $onGitHub = git ls-remote --tags origin "refs/tags/$Tag"
    if ($LASTEXITCODE -eq 0 -and -not $onGitHub) {
        git tag -d $Tag | Out-Null
        Fail "GitHub did not take the push. Nothing was published, and $Tag is removed here, so release.ps1 can run again."
    }
    Fail @"
The push failed, and it isn't certain that $Tag stayed off GitHub. No release was made. Before running release.ps1 again:
  1. If GitHub shows the tag:  git push origin :refs/tags/$Tag
  2. Either way:               git tag -d $Tag
"@
}

# --- Step 11: the GitHub release ---

# Creates the release with its files. When GitHub refuses it, the tag comes back off so release.ps1 can run again, but
# only once GitHub itself says there is no published release. A release that is public is never taken back.
function New-GitHubRelease([string]$Name, [string]$Version, [string]$NotesFile, [string[]]$Assets) {
    $Tag = "v$Version"
    $started = $true
    $global:LASTEXITCODE = 0
    # Not through Invoke-Quiet: gh shows its moving dots during the upload only when it writes straight to the window.
    try { gh release create $Tag @Assets --title "$Name $Tag" --notes-file $NotesFile --verify-tag }
    catch [Management.Automation.CommandNotFoundException], [Management.Automation.ApplicationFailedException] {
        Write-Host "    gh could not start: $($_.Exception.Message)" -ForegroundColor Yellow
        $started = $false
    }
    if ($started -and $LASTEXITCODE -eq 0) { Write-Host "    $Tag is published with $($Assets.Count) files"; return }

    $found = $false
    try {
        $answer = (gh release view $Tag --json isDraft,assets 2>&1 | Out-String).Trim()
        $found = $LASTEXITCODE -eq 0
    } catch [Management.Automation.CommandNotFoundException], [Management.Automation.ApplicationFailedException] {
        # A gh that never started made no release. One that ran before may have.
        $answer = if ($started) { $_.Exception.Message } else { 'release not found' }
    }
    if (-not $found -and $answer -notmatch 'release not found') {
        Fail @"
GitHub did not confirm the release, and it could not be asked what it has: $answer
$Tag is on GitHub. Look first with:  gh release view $Tag
  If the release is there, add any missing file with gh release upload.
  If it isn't, run these two and then release.ps1 again:
    git push origin :refs/tags/$Tag
    git tag -d $Tag
"@
    }
    $release = if ($found) { $answer | ConvertFrom-Json } else { $null }
    if ($release -and -not $release.isDraft) {
        $uploaded = @($release.assets | ForEach-Object { $_.name })
        $missing = @($Assets | Where-Object { (Split-Path $_ -Leaf) -notin $uploaded })
        if ($missing.Count) {
            Fail "$Tag is published, but $($missing.Count) file(s) are missing. Upload them with:`n  gh release upload $Tag $(($missing | ForEach-Object { "'$_'" }) -join ' ')"
        }
        Write-Host "WARNING: gh reported a failure, but $Tag is published with every file, so the release goes on." -ForegroundColor Yellow
        return
    }

    $draft = if ($release) { "`nIt left a draft behind. Delete it first with:  gh release delete $Tag" } else { '' }
    git push origin ":refs/tags/$Tag"
    if ($LASTEXITCODE -ne 0) {
        Fail "GitHub did not make the release, and $Tag could not be taken off again. Before running release.ps1 again:$draft`n  git push origin :refs/tags/$Tag`n  git tag -d $Tag"
    }
    git tag -d $Tag | Out-Null
    Fail "GitHub did not make the release. $Tag is off again, so release.ps1 can run again once the cause is fixed.$draft"
}

# --- Steps 12 to 15: after the release ---

$script:ReleaseLeft = [System.Collections.Generic.List[object]]::new()

# The release is public by now, so a failure here never stops the run. It prints the command that retries only this part,
# and step 15 lists it again.
function Invoke-AfterRelease([string]$What, [string]$Retry, [scriptblock]$Action) {
    try { & $Action | Out-Host }
    catch {
        Write-Host "WARNING: $What did not finish: $($_.Exception.Message)" -ForegroundColor Yellow
        Write-Host "  Retry only this with:  $Retry" -ForegroundColor Yellow
        $script:ReleaseLeft.Add([pscustomobject]@{ What = $What; Retry = $Retry })
    }
}

# thekiller.net lists every app's newest release, so its own workflow builds it again.
function Update-TheKillerSite {
    $retry = 'gh workflow run deploy.yml --repo SteveTheKiller/thekiller-site'
    Invoke-AfterRelease -What 'The thekiller.net refresh' -Retry $retry -Action {
        Invoke-Quiet { gh workflow run deploy.yml --repo SteveTheKiller/thekiller-site }
        if ($LASTEXITCODE -ne 0) { throw 'GitHub did not start it' }
        Write-Host '    GitHub is building the site again'
    }
}

# Live is what happens by itself from here, such as WinGet. ByHand is what no script does, such as the landing page upload.
function Show-ReleaseResult([string]$Name, [string]$Version, [string]$Url, [string[]]$Live = @(), [string[]]$ByHand = @()) {
    Write-Host "    $Name v$Version is live: $Url" -ForegroundColor Green
    foreach ($line in $Live) { Write-Host "    $line" }
    if (-not $script:ReleaseLeft.Count -and -not $ByHand.Count) { Write-Host '    Nothing is left to do here'; return }
    Write-Host '    Left to do:' -ForegroundColor Yellow
    foreach ($item in $script:ReleaseLeft) { Write-Host "      $($item.What):  $($item.Retry)" -ForegroundColor Yellow }
    foreach ($line in $ByHand) { Write-Host "      $line" -ForegroundColor Yellow }
}

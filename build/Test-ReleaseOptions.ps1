#Requires -Version 7
param([Parameter(Mandatory)][string]$EvidenceRoot,[switch]$RequireStore,[switch]$Preview,[switch]$FailedTests)
# Execute the real release entry point against synthetic packages. Only external command,
# signing API and network boundaries are modeled. No actual publishing command can run.
$ErrorActionPreference='Stop'
Set-StrictMode -Version Latest
Add-Type -AssemblyName System.IO.Compression.FileSystem
$repository=Split-Path -Parent $PSScriptRoot
if(Test-Path -LiteralPath $EvidenceRoot){throw 'Use a fresh evidence directory.'}
$root=Join-Path $EvidenceRoot 'fixture'
foreach($directory in @('build/kit','store','engine/KillerPdf.Engine','pdf-landing/engine','validation/benchmarks/1.9.1','bin/Release/net10.0-windows/publish/release-validation')){
    [IO.Directory]::CreateDirectory((Join-Path $root $directory))|Out-Null
}
foreach($name in @('release.ps1','KillerPDF.csproj','CHANGELOG.md','README.md','store/KillerPDF-Store-listing.csv','store/Submit-StoreRelease.ps1',
    'engine/KillerPdf.Engine/KillerPdf.Engine.csproj','build/kit/ReleaseSteps.ps1','build/release-validation.ps1','build/payload-security.ps1','build/Update-EngineSiteFacts.ps1','build/Test-GuiStartup.ps1','pdf-landing/engine/engine-site-facts.js')){
    Copy-Item -LiteralPath (Join-Path $repository $name) -Destination (Join-Path $root $name)
}
Get-ChildItem -LiteralPath (Join-Path $repository 'pdf-landing') -File|Where-Object{$_.Extension -in @('.html','.js')}|Copy-Item -Destination (Join-Path $root 'pdf-landing')
Copy-Item -LiteralPath (Join-Path $repository 'pdf-landing/i18n') -Destination (Join-Path $root 'pdf-landing/i18n') -Recurse
# The pages release.ps1 asks git for, because it rewrites them.
$global:releaseFactPages=@('README.md','pdf-landing/kp-i18n.js','pdf-landing/engine/engine-site-facts.js')+@(Get-ChildItem -LiteralPath (Join-Path $root 'pdf-landing') -Filter '*.html'|ForEach-Object{"pdf-landing/$($_.Name)"})
# Release metadata is fixture data, independent of the next development version.
[IO.File]::WriteAllText((Join-Path $root 'KillerPDF.csproj'),'<Project><PropertyGroup><Version>1.9.2</Version><ReleaseDate>2026-11-02</ReleaseDate></PropertyGroup><PropertyGroup /></Project>')
[IO.File]::WriteAllText((Join-Path $root 'engine/KillerPdf.Engine/KillerPdf.Engine.csproj'),'<Project><PropertyGroup><Version>1.9.2</Version></PropertyGroup></Project>')
[IO.File]::WriteAllText((Join-Path $root 'CHANGELOG.md'),"## [1.9.2] - 2026-11-02`n`nFixture release.`n`n### Fixed`n`n- Fixture validation.`n")
[IO.File]::WriteAllText((Join-Path $root 'engine/Fixture.cs'),'// fixture engine source')
[IO.File]::WriteAllText((Join-Path $root 'validation/benchmarks/1.9.1/benchmark-summary.csv'),"Version,Inputs`n1.9.1,20`n")
[IO.File]::WriteAllText((Join-Path $root 'validation/benchmarks/1.9.1/CORPUS.md'),'| Damaged-file safety | 80 |')
[IO.Directory]::CreateDirectory((Join-Path $root 'Strings'))|Out-Null
Get-ChildItem -LiteralPath (Join-Path $repository 'Strings') -File -Filter '*.xaml'|Copy-Item -Destination (Join-Path $root 'Strings')
$publish=Join-Path $root 'bin/Release/net10.0-windows/publish'
$payload=Join-Path $EvidenceRoot 'payload'
[IO.Directory]::CreateDirectory($payload)|Out-Null
. (Join-Path $root 'build/payload-security.ps1')
foreach($name in @('KillerPDF.App.exe','KillerPDF.App.dll','KillerPdf.Engine.dll')+$UnsignedThirdPartyFiles){[IO.File]::WriteAllBytes((Join-Path $payload $name),[byte[]]@(1,2,3))}
$zip=Join-Path $EvidenceRoot 'payload.zip'
[IO.Compression.ZipFile]::CreateFromDirectory($payload,$zip)
$compiler=@(& dotnet --list-sdks|ForEach-Object{if($_ -match '^(?<version>[^ ]+) \[(?<root>.+)\]$'){Join-Path $Matches.root ($Matches.version+'/Roslyn/bincore/csc.dll')}})[-1]
$source=Join-Path $EvidenceRoot 'Package.cs'
[IO.File]::WriteAllText($source,'[assembly:System.Reflection.AssemblyVersion("1.9.2.0")] public class Package {}')
$package=Join-Path $EvidenceRoot 'Package.dll'
& dotnet exec $compiler -nologo -target:library ('-out:'+$package) ('-resource:'+$zip+',KillerLauncher.payload.zip') ('-r:'+ [object].Assembly.Location) $source
if($LASTEXITCODE -ne 0){throw 'Fixture compilation failed.'}
foreach($name in @('KillerPDF.exe','KillerPDF-Portable.exe','KillerPDF-Store.exe')){Copy-Item -LiteralPath $package -Destination (Join-Path $publish $name)}
Copy-Item -LiteralPath $zip -Destination (Join-Path $publish 'KillerPDF-1.9.2-src.zip')
foreach($name in @('KillerPDF-linux-amd64.deb','KillerPDF-linux-x86_64.rpm','KillerPDF-linux-x86_64.tar.gz','KillerPDF-x86_64.AppImage','KillerPDF.apk')){[IO.File]::WriteAllText((Join-Path $publish $name),'fixture '+$name)}
$sums=@('Version  1.9.2')+@(foreach($name in @('KillerPDF.exe','KillerPDF-Portable.exe','KillerPDF-Store.exe','KillerPDF-linux-amd64.deb','KillerPDF-linux-x86_64.rpm','KillerPDF-linux-x86_64.tar.gz','KillerPDF-x86_64.AppImage','KillerPDF.apk','KillerPDF-1.9.2-src.zip')){
    $name+' '+(Get-FileHash -LiteralPath (Join-Path $publish $name)).Hash
})
[IO.File]::WriteAllLines((Join-Path $publish 'SHA256SUMS.txt'),[string[]]$sums)
# The reused run's package-key signature; the modeled gpg verifies it, so nothing reads the key's passphrase.
[IO.File]::WriteAllText((Join-Path $publish 'SHA256SUMS.txt.sig'),'fixture signature')
foreach($suite in @('engine','desktop')){
    $assembly=if($suite -eq 'engine'){'KillerPdf.Engine.Tests.dll'}else{'KillerPDF.Tests.dll'}
    $trx='<TestRun><TestDefinitions><UnitTest storage="C:/fixture/'+$assembly+'" /></TestDefinitions><Results><UnitTestResult outcome="Passed" /></Results><ResultSummary outcome="Completed"><Counters total="1" executed="1" passed="1" failed="0" notExecuted="0" /></ResultSummary></TestRun>'
    [IO.File]::WriteAllText((Join-Path $publish ('release-validation/'+$suite+'.trx')),$trx)
}
# -FailedTests: a failed engine test and no app tests at all must not stop the release.
if($FailedTests){
    $engineResult=Join-Path $publish 'release-validation/engine.trx'
    [IO.File]::WriteAllText($engineResult,[IO.File]::ReadAllText($engineResult).Replace('<UnitTestResult outcome="Passed" />','<UnitTestResult testName="A.Broken" outcome="Failed" />'))
    [IO.File]::Delete((Join-Path $publish 'release-validation/desktop.trx'))
}
. (Join-Path $root 'build/release-validation.ps1')
$head='1111111111111111111111111111111111111111'
Save-ReleaseDryRun -PublishDirectory $publish -Version '1.9.2' -SourceCommit $head -Signed $true
$global:releaseOptionEvents=[Collections.Generic.List[string]]::new()
function global:git {
    $command=$args -join ' '
    $global:LASTEXITCODE=0
    if($command -eq 'ls-remote --heads origin'){return "1111111111111111111111111111111111111111`trefs/heads/main"}
    if($command -like 'symbolic-ref *'){return 'refs/remotes/origin/main'}
    if($command -eq 'rev-parse --abbrev-ref HEAD'){return 'main'}
    if($command -like 'rev-parse *'){return '1111111111111111111111111111111111111111'}
    # PowerShell drops a lone -- on the way into a function.
    if($command -like 'ls-files *README.md *'){return $global:releaseFactPages}
    if($command -match 'ls-files'){return 'engine/Fixture.cs'}
    if($command -like 'show -s *'){return 'A fixture commit'}
    if($command -like 'status *' -or $command -like 'fetch *' -or $command -like 'rev-list *' -or $command -like 'ls-remote --tags *' -or $command -like 'tag --list *'){return}
    if($args[0] -in @('add','commit','push','tag')){$global:releaseOptionEvents.Add('git '+$command);return}
    throw 'Unexpected offline git command.'
}
function global:dotnet {
    $global:LASTEXITCODE=0
    if($args[0] -eq 'list'){$global:releaseOptionEvents.Add('audit');return 'No vulnerable packages.'}
    throw 'The reusable release reran a build or test command.'
}
function global:gh {$global:releaseOptionEvents.Add('gh '+($args -join ' '));$global:LASTEXITCODE=0}
function global:wsl.exe {
    $global:releaseOptionEvents.Add('wsl '+($args -join ' '));$global:LASTEXITCODE=0
    # gpg's status line for the package key's signature, which release.ps1 checks the fingerprint of.
    if($args -contains '--verify'){'[GNUPG:] VALIDSIG 4E56189FB92F45E209477D2434EB09426BAF83A0 2026-12-21 0 0 4 0 22 10 00 4E56189FB92F45E209477D2434EB09426BAF83A0'}
}
function global:Get-AuthenticodeSignature {
    param([string]$LiteralPath)
    $global:releaseOptionEvents.Add('signature '+[IO.Path]::GetFileName($LiteralPath))
    [pscustomobject]@{Status=[Management.Automation.SignatureStatus]::Valid;SignatureType='Authenticode'}
}
function global:Start-Process {throw 'The reusable release reran a startup or installer test.'}
function global:Invoke-WebRequest {$global:releaseOptionEvents.Add('store-network');throw 'Store network boundary reached.'}
function global:Invoke-RestMethod {$global:releaseOptionEvents.Add('store-network');throw 'Store network boundary reached.'}
$options=@{ReuseDryRun=$true;SkipStoreSubmission=(!$RequireStore);DryRun=[bool]$Preview}
# release.ps1 writes its error and ends with an exit code, so both are read here.
$failure=$null
$previousTemp=$env:TEMP
$env:TEMP=$EvidenceRoot
$previousSettings=@{}
foreach($name in @('KILLER_STORE_TENANT_ID','KILLER_STORE_CLIENT_ID','KILLER_STORE_CLIENT_SECRET','KILLER_STORE_SELLER_ID')){
    $previousSettings[$name]=[Environment]::GetEnvironmentVariable($name,'Process')
    [Environment]::SetEnvironmentVariable($name,'offline-fixture','Process')
}
try {
    $said=(& (Join-Path $root 'release.ps1') @options 6>&1|Out-String)
    if($LASTEXITCODE -ne 0){$failure=[regex]::Match($said,'(?s)ERROR: .*').Value}
}
catch {$failure=$_.Exception.Message}
finally {
    $env:TEMP=$previousTemp
    foreach($name in $previousSettings.Keys){[Environment]::SetEnvironmentVariable($name,$previousSettings[$name],'Process')}
}
$events=@($global:releaseOptionEvents)
[IO.File]::WriteAllLines((Join-Path $EvidenceRoot 'boundary-events.txt'),[string[]]$events)
if($RequireStore){
    if(!$failure -or @($events|Where-Object{$_ -like 'gh *' -or $_ -like 'git push *'}).Count){throw 'Default Store preflight did not stop before simulated publication.'}
    if($failure -notmatch 'Store (credential|network)'){throw $failure}
    Write-Output 'PASS Store preflight remains enabled by default.'
}elseif($Preview){
    if($failure){throw $failure}
    if(@($events|Where-Object{$_ -like 'gh *' -or $_ -like 'git push *' -or $_ -like 'git tag *' -or $_ -eq 'store-network'}).Count){throw 'DryRun reached a modeled publication or Store boundary.'}
    Write-Output 'PASS reusable DryRun stops before publication and skips the Store.'
}else{
    if($failure){throw $failure}
    $created=@($events|Where-Object{$_ -like 'gh release create *'})
    if($created.Count -ne 1){throw 'Release did not reach the modeled GitHub publication boundary.'}
    foreach($name in @('KillerPDF.exe','KillerPDF-Portable.exe','KillerPDF-Store.exe','KillerPDF-linux-amd64.deb','KillerPDF-linux-x86_64.rpm','KillerPDF-linux-x86_64.tar.gz','KillerPDF-x86_64.AppImage','KillerPDF.apk','KillerPDF-1.9.2-src.zip','SHA256SUMS.txt')){
        if(!$created[0].Contains('\'+$name+' ')){throw "The GitHub release was created without $name."}
    }
    if(!$created[0].Contains('\SHA256SUMS.txt.sig')){throw 'The GitHub release was created without SHA256SUMS.txt.sig.'}
    if(@($events|Where-Object{$_ -like 'wsl --exec gpg --batch --status-fd 1 --verify *'}).Count -ne 1){throw 'The reused SHA256SUMS.txt.sig was not verified.'}
    if(@($events|Where-Object{$_ -like '*--detach-sign*'}).Count){throw 'The reusable release signed SHA256SUMS.txt again.'}
    if(@($events|Where-Object{$_ -eq 'audit'}).Count -ne 3){throw 'Live dependency audits were not retained.'}
    if(@($events|Where-Object{$_ -like 'signature *'}).Count -ne 12+3*$UnsignedThirdPartyFiles.Count){throw 'Package and embedded signature checks were not retained.'}
    if(@($events|Where-Object{$_ -eq 'store-network'}).Count){throw 'The skipped Store was contacted.'}
    if($FailedTests){
        foreach($note in @('1 of 1 engine tests failed: A.Broken','The app tests have no saved result.','The website keeps its engine numbers.')){
            if(!$said.Contains($note)){throw "The release did not say: $note"}
        }
        Write-Output 'PASS failed and missing test results are noted and the release goes on.'
        return
    }
    Write-Output 'PASS reusable command skips tests and both Store calls, retaining audits, signatures, checksums and release flow. All publication boundaries were modeled.'
}

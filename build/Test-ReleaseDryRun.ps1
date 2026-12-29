#Requires -Version 5.1
param([Parameter(Mandatory)][string]$EvidenceRoot)
# Offline behavioral checks. All files belong to the supplied fresh fixture directory.
$ErrorActionPreference='Stop'
Set-StrictMode -Version Latest
$repository=Split-Path -Parent $PSScriptRoot
if(Test-Path -LiteralPath $EvidenceRoot){throw 'Use a fresh evidence directory.'}
[IO.Directory]::CreateDirectory($EvidenceRoot)|Out-Null
. (Join-Path $PSScriptRoot 'release-validation.ps1')
$publish=Join-Path $EvidenceRoot 'publish'
[IO.Directory]::CreateDirectory((Join-Path $publish 'release-validation'))|Out-Null
$head='1111111111111111111111111111111111111111'
foreach($name in @('KillerPDF.exe','KillerPDF-Portable.exe','KillerPDF-Store.exe','KillerPDF-linux-amd64.deb','KillerPDF-linux-x86_64.rpm','KillerPDF-linux-x86_64.tar.gz','KillerPDF-x86_64.AppImage','KillerPDF.apk','KillerPDF-1.9.2-src.zip','SHA256SUMS.txt')){
    [IO.File]::WriteAllText((Join-Path $publish $name),'original '+$name)
}
foreach($suite in @('engine','desktop')){
    $assembly=if($suite -eq 'engine'){'KillerPdf.Engine.Tests.dll'}else{'KillerPDF.Tests.dll'}
    $trx='<TestRun><TestDefinitions><UnitTest storage="C:/fixture/'+$assembly+'" /></TestDefinitions><Results><UnitTestResult outcome="Passed" /></Results><ResultSummary outcome="Completed"><Counters total="1" executed="1" passed="1" failed="0" notExecuted="0" /></ResultSummary></TestRun>'
    [IO.File]::WriteAllText((Join-Path $publish ('release-validation/'+$suite+'.trx')),$trx)
}
Save-ReleaseDryRun -PublishDirectory $publish -Version '1.9.2' -SourceCommit $head -Signed $true
$proof=Read-ReleaseDryRun -PublishDirectory $publish -Version '1.9.2' -SourceCommit $head
if($proof.SourceCommit -ne $head){throw 'Matching signed dry run was not reused.'}
Write-Output 'PASS exact successful signed dry run is reusable.'

function Reject([scriptblock]$Action,[string]$Expected){
    try{& $Action}catch{if($_.Exception.Message -notlike ('*'+$Expected+'*')){throw};return}
    throw ('Expected rejection: '+$Expected)
}
$receipt=Join-Path $publish 'release-validation.json'
$receiptBytes=[IO.File]::ReadAllBytes($receipt)
Reject {Read-ReleaseDryRun $publish '1.9.2' ('2'*40)} 'source/version changed'
Reject {Read-ReleaseDryRun $publish '1.9.3' $head} 'source/version changed'
foreach($name in @('KillerPDF.exe','KillerPDF-Portable.exe','KillerPDF-Store.exe','KillerPDF-linux-amd64.deb','KillerPDF-linux-x86_64.rpm','KillerPDF-linux-x86_64.tar.gz','KillerPDF-x86_64.AppImage','KillerPDF.apk','KillerPDF-1.9.2-src.zip','SHA256SUMS.txt')){
    $file=Join-Path $publish $name
    $bytes=[IO.File]::ReadAllBytes($file)
    try{
        [IO.File]::AppendAllText($file,'changed')
        Reject {Read-ReleaseDryRun $publish '1.9.2' $head} 'Dry-run file changed'
    }finally{[IO.File]::WriteAllBytes($file,$bytes)}
}
Write-Output 'PASS changed commit/version, three Windows packages, four Linux packages, the Android app, source archive and checksums are rejected.'

Save-ReleaseDryRun $publish '1.9.2' $head $false
Reject {Read-ReleaseDryRun $publish '1.9.2' $head} 'unsigned dry run'
[IO.File]::WriteAllBytes($receipt,$receiptBytes)
$desktop=Join-Path $publish 'release-validation/desktop.trx'
$original=[IO.File]::ReadAllText($desktop)
# A test result only gets a note. None of these stops the rehearsal or the release that reuses it.
$results=Join-Path $publish 'release-validation'
$record=Join-Path $results 'source.json'
function Write-Record([string]$Commit,[string]$Version,[bool]$Dirty){
    [IO.File]::WriteAllText($record,(@{Commit=$Commit;Version=$Version;Dirty=$Dirty;Finished='2026-11-02T10:00:00'}|ConvertTo-Json))
}
function Expect-Note([string]$Expected){
    $said=(Show-ReleaseTestResult $results @($head) '1.9.2.0' 6>&1|Out-String)
    if(!$said.Contains($Expected)){throw "Expected '$Expected' in: $said"}
    if($said.Contains('The release goes on.') -ne ($Expected -ne 'Tests passed on 1111111')){throw "Wrong ending: $said"}
}
Write-Record $head '1.9.2.0' $false
Expect-Note 'Tests passed on 1111111'
foreach($case in @(
    @{Text=$original.Replace('<UnitTestResult outcome="Passed" />','<UnitTestResult testName="A.Broken" outcome="Failed" />');Note='1 of 1 app tests failed: A.Broken'},
    @{Text=$original.Replace('<UnitTestResult outcome="Passed" />','<UnitTestResult testName="A.Skipped" outcome="NotExecuted" />');Note='1 of 1 app tests did not run: A.Skipped'},
    @{Text=$original.Replace('total="1"','total="0"');Note='The saved result of the app tests is incomplete.'},
    @{Text=$original.Replace('KillerPDF.Tests.dll','Other.Tests.dll');Note='The saved result of the app tests is incomplete.'},
    @{Text='not a test result';Note='The saved result of the app tests cannot be read.'}
)){
    [IO.File]::WriteAllText($desktop,$case.Text)
    Expect-Note $case.Note
    Save-ReleaseDryRun $publish '1.9.2' $head $true
    Read-ReleaseDryRun $publish '1.9.2' $head|Out-Null
}
[IO.File]::Delete($desktop)
Expect-Note 'The app tests have no saved result.'
Save-ReleaseDryRun $publish '1.9.2' $head $true
Read-ReleaseDryRun $publish '1.9.2' $head|Out-Null
[IO.File]::WriteAllText($desktop,$original)
Write-Record ('2'*40) '1.9.2.0' $false
Expect-Note 'test.ps1 ran on 2222222, not on this commit.'
Write-Record $head '1.9.1.0' $false
Expect-Note 'test.ps1 ran on version 1.9.1.0.'
Write-Record $head '1.9.2.0' $true
Expect-Note 'test.ps1 ran with uncommitted changes.'
[IO.File]::WriteAllText($record,'{')
Expect-Note 'The record of the test run cannot be read.'
[IO.File]::Delete($record)
Expect-Note 'test.ps1 did not run to its end'
Write-Output 'PASS failed, skipped, incomplete, unreadable, missing and older test results only get a note.'
Reset-ReleaseDryRun $publish
if([IO.File]::Exists((Join-Path $publish 'release-validation/engine.trx')) -or [IO.File]::Exists($desktop)){
    throw 'A new run retained old test results.'
}
Reject {Read-ReleaseDryRun $publish '1.9.2' $head} 'did not complete'
$before=[IO.File]::ReadAllBytes($receipt)
[IO.File]::Delete($receipt)
Reject {Read-ReleaseDryRun $publish '1.9.2' $head} 'No reusable dry-run record'
[IO.File]::WriteAllBytes($receipt,$before)
Write-Output 'PASS unsigned, interrupted and missing rehearsals are rejected.'

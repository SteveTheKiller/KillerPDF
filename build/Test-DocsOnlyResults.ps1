#Requires -Version 5.1
param([Parameter(Mandatory)][string]$EvidenceRoot)
# Runs the real test.ps1 in a throwaway repository with a stand-in dotnet that always fails, so a
# full test run ends RED and only carried results can end GREEN.
$ErrorActionPreference='Stop'
Set-StrictMode -Version Latest
$repository=Split-Path -Parent $PSScriptRoot
if(Test-Path -LiteralPath $EvidenceRoot){throw 'Use a fresh evidence directory.'}
$EvidenceRoot=[IO.Directory]::CreateDirectory($EvidenceRoot).FullName
$fixture=Join-Path $EvidenceRoot 'repo'
$fakeBin=Join-Path $EvidenceRoot 'bin'
$results=Join-Path $fixture 'test-results'
[IO.Directory]::CreateDirectory($fakeBin)|Out-Null
[IO.File]::WriteAllText((Join-Path $fakeBin 'dotnet.cmd'),"@exit /b 1`r`n")

function Put([string]$Path,[string]$Text){
    $full=Join-Path $fixture $Path
    [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($full))|Out-Null
    [IO.File]::WriteAllText($full,$Text)
}
function Git-Fixture{
    & git -C $fixture -c user.name=fixture -c user.email=fixture@example.invalid -c commit.gpgsign=false -c core.autocrlf=false -c core.hooksPath=none @args
    if($LASTEXITCODE -ne 0){throw "git $args failed."}
}
function Commit-Fixture([string]$Message){
    Git-Fixture add -A
    Git-Fixture commit -q -m $Message
    return (Git-Fixture rev-parse HEAD).Trim()
}
function Put-Results([string]$Commit,[string]$Version='1.2.3.0',[bool]$Dirty=$false,[string]$Outcome='Passed'){
    foreach($suite in @('engine','desktop')){
        $assembly=if($suite -eq 'engine'){'KillerPdf.Engine.Tests.dll'}else{'KillerPDF.Tests.dll'}
        Put "test-results/$suite.trx" ('<TestRun><TestDefinitions><UnitTest storage="C:/fixture/'+$assembly+'" /></TestDefinitions><Results><UnitTestResult outcome="'+$Outcome+'" /></Results><ResultSummary outcome="Completed"><Counters total="1" executed="1" passed="1" failed="0" notExecuted="0" /></ResultSummary></TestRun>')
    }
    Put 'test-results/source.json' (@{Commit=$Commit;Version=$Version;Dirty=$Dirty;Finished='2026-01-02T03:04:05.0000000-08:00'}|ConvertTo-Json)
}
$shell=(Get-Process -Id $PID).Path
function Run-Tests{
    $path=$env:PATH
    try{
        $env:PATH=$fakeBin+[IO.Path]::PathSeparator+$path
        $output=& $shell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $fixture 'test.ps1')
        return [pscustomobject]@{Exit=$LASTEXITCODE;Text=($output -join "`n")}
    }finally{$env:PATH=$path}
}
function Expect-Carried([string]$Case,[string]$Tested,[string]$Head){
    $run=Run-Tests
    if($run.Exit -ne 0){throw "$Case should keep the earlier results: $($run.Text)"}
    $record=[IO.File]::ReadAllText((Join-Path $results 'source.json'))
    $json=$record|ConvertFrom-Json
    if($json.Commit -cne $Head -or $json.TestedCommit -cne $Tested -or $json.Dirty -or $json.Version -cne '1.2.3.0'){throw "$Case wrote a wrong record: $record"}
    if($record -notlike '*2026-01-02T03:04:05*'){throw "$Case changed when the tests finished: $record"}
    if($run.Text -notlike '*no tests ran*'){throw "$Case did not say that no tests ran."}
    Write-Output "PASS carried: $Case"
}
function Expect-FullRun([string]$Case){
    $run=Run-Tests
    if($run.Exit -eq 0){throw "$Case must run the tests again."}
    if($run.Text -notlike '*Release build failed*'){throw "$Case stopped before the full run: $($run.Text)"}
    if(Test-Path -LiteralPath (Join-Path $results 'source.json')){throw "$Case left old results in place."}
    Write-Output "PASS full run: $Case"
}

[IO.Directory]::CreateDirectory($fixture)|Out-Null
& git init -q $fixture
Put 'build/release-validation.ps1' ([IO.File]::ReadAllText((Join-Path $PSScriptRoot 'release-validation.ps1')))
Put 'test.ps1' ([IO.File]::ReadAllText((Join-Path $repository 'test.ps1')))
Put 'KillerPDF.csproj' '<Project><PropertyGroup><FileVersion>1.2.3.0</FileVersion></PropertyGroup></Project>'
Put '.gitignore' 'test-results/'
Put 'Shell/App.cs' 'class App { static int Answer() { return 42; } }'
Put 'README.md' 'one'
$base=Commit-Fixture 'base'

Put-Results $base
Expect-FullRun 'the same commit again'

Put 'pdf-landing/screenshots/05.webp' 'new shot'
$shot=Commit-Fixture 'shot'
Put-Results $base
Expect-Carried 'a landing screenshot' $base $shot

# The second docs commit still measures from the commit that was really tested.
Put 'README.md' 'two'
Put 'validation/benchmarks/1.2.3/report.md' 'corpus'
Put 'docs/banner.png' 'art'
Put 'KillerPDF.pdf' 'guide'
Put 'pdf-landing/corpus-results.html' 'corpus page'
$docs=Commit-Fixture 'docs'
Expect-Carried 'README, corpus report, docs and guide after an earlier carry' $base $docs

foreach($path in @('Shell/App.cs','CHANGELOG.md','pdf-landing/help.html','pdf-landing/kp-i18n.js','pdf-landing/shortcuts.generated.js','docs/Sample.cs','validation/Extra.xaml','Strings/en.xaml','release.ps1')){
    $before=(Git-Fixture rev-parse HEAD).Trim()
    Put $path ('changed '+$path)
    Put 'pdf-landing/index.html' ('mixed with '+$path)
    $null=Commit-Fixture $path
    Put-Results $before
    Expect-FullRun $path
}

$before=(Git-Fixture rev-parse HEAD).Trim()
Git-Fixture mv Shell/App.cs docs/app.txt
$null=Commit-Fixture 'move code into docs'
Put-Results $before
Expect-FullRun 'code moved into docs'

$before=(Git-Fixture rev-parse HEAD).Trim()
Put 'README.md' 'three'
$readme=Commit-Fixture 'readme'
Put-Results $before -Version '1.2.2.0'
Expect-FullRun 'another version'
Put-Results $before -Dirty $true
Expect-FullRun 'results from uncommitted changes'
Put-Results $before -Outcome 'Failed'
Expect-FullRun 'failed results'
Put-Results ('1'*40)
Expect-FullRun 'an unknown tested commit'
Expect-FullRun 'no results at all'
Put-Results $before
Put 'README.md' 'uncommitted'
Expect-FullRun 'uncommitted docs'
Git-Fixture checkout -q -- README.md
Put-Results $readme
Git-Fixture checkout -q $before
Expect-FullRun 'results from a later commit'

# A docs file that a test starts reading has to leave the docs list.
. (Join-Path $PSScriptRoot 'release-validation.ps1')
$read=0
foreach($folder in @('KillerPDF.Tests','engine/KillerPdf.Engine.Tests')){
    foreach($file in Get-ChildItem -LiteralPath (Join-Path $repository $folder) -Recurse -Filter *.cs|Where-Object{$_.FullName -notmatch '[\\/](bin|obj)[\\/]'}){
        foreach($match in [regex]::Matches([IO.File]::ReadAllText($file.FullName),'"(pdf-landing|docs|validation)"((?:\s*,\s*"[^"]+")+)')){
            $path=$match.Groups[1].Value+'/'+((@([regex]::Matches($match.Groups[2].Value,'"([^"]+)"')|ForEach-Object{$_.Groups[1].Value})) -join '/')
            if($path -notmatch '\.[A-Za-z0-9]+$'){continue}
            $read++
            if(Test-ReleaseDocsOnlyPath $path){throw "$($file.Name) reads $path, so it cannot count as docs only."}
        }
    }
}
if($read -lt 3){throw 'The scan for docs that tests read found too few files to be working.'}
Write-Output 'PASS every site file the tests read still needs a test run.'

# Windows PowerShell 5.1 or PowerShell 7. All editor runs use the Null device.
[CmdletBinding()]
param(
    [ValidateSet('test','build','profile','release','arenas','station','dock','tide','forge','stratus','bathyal')]
    [string[]] $Steps = @('test','build'),
    [ValidatePattern('^[a-zA-Z0-9_-]+$')] [string] $Tag = ('editor-' + (Get-Date -Format 'yyyyMMdd-HHmmss')),
    [string] $Editor = $env:UNITY_EDITOR,
    [ValidateRange(60,7200)] [int] $TimeoutSeconds = 1800
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$root = (Get-Item -LiteralPath "$PSScriptRoot\..\..").FullName
if (!$Editor) {
    $line = Get-Content -LiteralPath "$root\ProjectSettings\ProjectVersion.txt" -TotalCount 1
    if ($line -notmatch '^m_EditorVersion:\s+([0-9a-zA-Z.]+)$') { throw 'Unity version missing' }
    $Editor = "$env:ProgramFiles\Unity\Hub\Editor\$($Matches[1])\Editor\Unity.exe"
}
$editorPath = (Resolve-Path -LiteralPath $Editor).Path
if (Test-Path -LiteralPath "$root\Temp\UnityLockfile") {
    throw 'Project already open or locked. Close its editor before running the batch.'
}
$folder = [IO.Directory]::CreateDirectory("$root\Logs\$Tag").FullName
$methods = @{
    build='BuildWindows'; profile='BuildProfile'; release='BuildRelease'
    arenas='RebuildArenas'; station='RebuildStation'; dock='RebuildDock'
    tide='RebuildTide'; forge='RebuildForge'; stratus='RebuildStratus'; bathyal='RebuildBathyal'
}
$xml = "$folder\EditMode.xml"
foreach ($step in $Steps) {
    $log = "$folder\$step.log"
    if ((Test-Path -LiteralPath $log) -or ($step -eq 'test' -and (Test-Path -LiteralPath $xml))) {
        throw "Log already exists for $step. Pick another -Tag."
    }
    $extra = if ($step -eq 'test') {
        "-runTests -testPlatform EditMode -testResults ""$xml"""
    } else {
        "-quit -executeMethod ProjectBuilder.$($methods[$step])"
    }
    $line = "-batchmode -nographics -projectPath ""$root"" -logFile ""$log"" $extra"
    Write-Host "Unity $step -> $log"
    $process = Start-Process -FilePath $editorPath -WindowStyle Hidden -WorkingDirectory $root -ArgumentList $line -PassThru
    if (!$process.WaitForExit(1000*$TimeoutSeconds)) {
        throw "Editor timeout. Check process $($process.Id) and $log before retrying."
    }
    $lines = Get-Content -LiteralPath $log -Encoding UTF8
    $bad = @($lines -match 'error CS\d+|^Shader error|^Fatal error|^Error building|^Aborting batchmode|^BuildFailedException')
    $failed = ($process.ExitCode -ne 0 -or $bad.Count -gt 0)
    if ($step -eq 'test') {
        if (!(Test-Path -LiteralPath $xml)) { $failed = $true }
        else {
            $doc = [xml](Get-Content -LiteralPath $xml -Raw -Encoding UTF8)
            $a = $doc.'test-run'
            Write-Host "EditMode $($a.passed)/$($a.total) failed=$($a.failed) skipped=$($a.skipped)"
            if ($a.result -ne 'Passed' -or [int]$a.total -eq 0 -or $a.passed -ne $a.total) {
                $failed = $true
                foreach ($node in ($doc.SelectNodes('//test-case[@result!="Passed"]') | Select-Object -First 10)) {
                    $failure = $node.SelectSingleNode('failure/message')
                    Write-Host $node.fullname
                    if ($failure) { Write-Host $failure.InnerText }
                }
            }
        }
    }
    if ($step -in 'build','profile','release' -and !($lines -match 'Windows build succeeded:')) { $failed = $true }
    if ($step -eq 'arenas' -and !($lines -match 'TIDE_BAKE Arenas rebuilt')) { $failed = $true }
    if ($failed) {
        $bad | Select-Object -First 16 | ForEach-Object { Write-Host $_ }
        throw "$step failed with exit $($process.ExitCode). Inspect $log"
    }
    $lines -match 'Windows build succeeded:|^TIDE_BAKE|^Shader warning ' | ForEach-Object { Write-Host $_ }
}

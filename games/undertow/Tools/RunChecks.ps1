# Run from a built UndertowEditor project. No controller or dedicated GPU required.
[CmdletBinding()]
param(
    [string]$Engine = $env:UE_ROOT,
    [ValidateSet('trials','basin','controls','sprint','instinct','squad')]
    [string[]]$Suites = @('trials','basin','controls','sprint','instinct','squad')
)
$ErrorActionPreference = 'Stop'
if (-not $Engine) { throw 'Pass -Engine with your UE_5.9 installation directory or set UE_ROOT.' }
$editor = (Resolve-Path -LiteralPath "$Engine\Engine\Binaries\Win64\UnrealEditor-Cmd.exe").Path
$project = (Resolve-Path -LiteralPath "$PSScriptRoot\..\Undertow.uproject").Path
$root = Split-Path -Parent $project
if (-not (Test-Path -LiteralPath "$root\Content\Payload\m01.utm")) {
    throw 'First run tools/restore_assets.py undertow from the repository root.'
}
if (-not (Test-Path -LiteralPath "$root\Binaries\Win64\UnrealEditor-Undertow.dll")) {
    throw 'Build UndertowEditor Win64 Development before running checks.'
}
foreach ($suite in $Suites) {
    $out = Join-Path $root "Saved\Checks\$suite"
    $null = New-Item -ItemType Directory -Force -Path $out
    $log = Join-Path $out ("run-" + [guid]::NewGuid().ToString('N') + ".log")
    $arguments = @(
        ('"{0}"' -f $project), '-game', '-unattended', '-nullrhi', '-NoShaderCompile',
        '-NoSound', '-nosplash', '-nop4', '-NoLiveCoding', '-NoCrashDialog',
        '-NoAnalytics', '-NoSteam', '-NoLogTimes', "-TideQA=$suite",
        ('-TideOut="{0}"' -f $out), ('-abslog="{0}"' -f $log)
    )
    $process = Start-Process -FilePath $editor -ArgumentList $arguments -PassThru -WindowStyle Hidden
    if (-not $process.WaitForExit(1200000)) {
        throw "Check timed out. See process $($process.Id) and $log"
    }
    if ($process.ExitCode -ne 0) { throw "Engine exited with code $($process.ExitCode). See $log" }
    $report = Get-Content -LiteralPath $log -Raw
    $pattern = if ($suite -eq 'squad') {
        'TIDE squad checks [1-9]\d* failures 0\b'
    } else {
        "TIDE $suite [1-9]\d* checks 0 failures\b"
    }
    if ($report -match '(?im)^Log\w+: (?:Fatal|Error):|TIDE .* assertions failed|Ensure condition failed|Assertion failed:') {
        throw "Engine error in $suite. See $log"
    }
    if ($report -notmatch $pattern) { throw "Passing summary missing from $log" }
    Write-Output $Matches[0]
}

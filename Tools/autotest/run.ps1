<#
.SYNOPSIS
  Runs the real Unity game headlessly-from-the-user's-view: opens the project in batch mode, plays a JSON script
  (Tools/autotest/scripts/*.json), takes screenshots, scans the log and prints a short summary.

.DESCRIPTION
  Exit codes:  0 = all OK,  1 = a step/assert failed, a game error was logged, compile error, crash or timeout,
               2 = the Unity editor has this project open (close it first),  3 = Unity.exe not found / bad arguments.
  Output:      Tools/autotest/out/<timestamp>/  report.json, NN_name.png, game_log.txt (game's own log copy), unity.log (full editor log)

.PARAMETER Script      Script file, or a bare name from Tools/autotest/scripts (smoke | ui_tour | war). Default smoke.
.PARAMETER Resolution  WxH, default 1600x900 (the size of the screenshots).
.PARAMETER TimeoutSec  Hard limit for the game process (default 900); the script has its own "timeout" too.
.PARAMETER Mode        Player (default: builds BuildAutoTest on demand, real window, screenshots work) or Editor (batch-mode editor, NO screenshots).
.PARAMETER Rebuild     Force a player rebuild.

.EXAMPLE
  powershell -ExecutionPolicy Bypass -File Tools/autotest/run.ps1 -Script smoke
#>
[CmdletBinding()]
param(
    [string]$Script = 'smoke',
    [string]$Resolution = '1600x900',
    [int]$TimeoutSec = 900,
    [ValidateSet('Player', 'Editor')][string]$Mode = 'Player',
    [switch]$Rebuild
)

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path

function Fail([int]$code, [string]$msg) { Write-Host $msg -ForegroundColor Red; exit $code }

# ---- script file ---------------------------------------------------------------------------------------------------
$scriptFile = $null
foreach ($cand in @($Script, (Join-Path $root $Script), (Join-Path $PSScriptRoot "scripts\$Script"), (Join-Path $PSScriptRoot "scripts\$Script.json"))) {
    if ($cand -and (Test-Path -LiteralPath $cand -PathType Leaf)) { $scriptFile = (Resolve-Path -LiteralPath $cand).Path; break }
}
if (-not $scriptFile) { Fail 3 "Script not found: $Script (looked in Tools/autotest/scripts)" }
if ($Resolution -notmatch '^(\d+)x(\d+)$') { Fail 3 "Bad -Resolution '$Resolution', expected e.g. 1600x900" }
$resW = [int]$Matches[1]; $resH = [int]$Matches[2]

# ---- is the editor open on this project? ---------------------------------------------------------------------------
function Test-EditorOpen {
    $norm = { param($s) ($s -replace '/', '\').TrimEnd('\').ToLowerInvariant() }
    $me = & $norm $root
    foreach ($p in @(Get-CimInstance Win32_Process -Filter "Name='Unity.exe'" -ErrorAction SilentlyContinue)) {
        if ($p.CommandLine) {
            $cl = ($p.CommandLine -replace '/', '\').ToLowerInvariant()
            if ($cl.Contains($me)) { return $true }
        }
    }
    # Unity holds Temp/UnityLockfile open exclusively while a project is open (a stale file left by a crash is not held)
    $lock = Join-Path $root 'Temp\UnityLockfile'
    if (Test-Path -LiteralPath $lock) {
        try { $fs = [System.IO.File]::Open($lock, 'Open', 'ReadWrite', 'None'); $fs.Close() } catch { return $true }
    }
    return $false
}
if (Test-EditorOpen) { Fail 2 "Close the Unity editor first. This project is open in a running editor (Temp\UnityLockfile is locked / Unity.exe has it as -projectPath); Unity cannot open one project twice." }

# ---- Unity.exe for the version in ProjectVersion.txt -----------------------------------------------------------------
$verLine = Select-String -Path (Join-Path $root 'ProjectSettings\ProjectVersion.txt') -Pattern '^m_EditorVersion:\s*(\S+)' | Select-Object -First 1
if (-not $verLine) { Fail 3 'Cannot read m_EditorVersion from ProjectSettings\ProjectVersion.txt' }
$version = $verLine.Matches[0].Groups[1].Value

function Find-UnityExe([string]$ver) {
    $c = New-Object System.Collections.Generic.List[string]
    if ($env:UNITY_EXE) { $c.Add($env:UNITY_EXE) }
    $c.Add("$env:ProgramFiles\Unity\Hub\Editor\$ver\Editor\Unity.exe")                                   # Hub default
    $c.Add("${env:ProgramFiles(x86)}\Unity\Hub\Editor\$ver\Editor\Unity.exe")
    $hub = Join-Path $env:APPDATA 'UnityHub'
    foreach ($f in 'secondaryInstallPath.json', 'editors-v2.json', 'editors.json') {                       # Hub config: custom install folder / editor list
        $p = Join-Path $hub $f
        if (-not (Test-Path -LiteralPath $p)) { continue }
        $raw = Get-Content -LiteralPath $p -Raw
        if ($f -like 'secondary*') {
            $dir = try { $raw | ConvertFrom-Json } catch { $null }
            if ($dir -is [string] -and $dir) { $c.Add((Join-Path $dir "$ver\Editor\Unity.exe")) }
        } else {
            foreach ($m in [regex]::Matches($raw, '"location"\s*:\s*\[?\s*"([^"]+Unity\.exe)"')) {
                $loc = $m.Groups[1].Value -replace '\\\\', '\'
                if ($loc -like "*$ver*") { $c.Add($loc) }
            }
        }
    }
    foreach ($key in 'HKLM:\SOFTWARE\Unity Technologies\Installer', 'HKCU:\Software\Unity Technologies\Installer') {   # registry (installer-based editors)
        if (-not (Test-Path $key)) { continue }
        foreach ($sub in Get-ChildItem $key -ErrorAction SilentlyContinue) {
            $loc = (Get-ItemProperty $sub.PSPath -ErrorAction SilentlyContinue).'Location x64'
            if ($loc -and $sub.PSChildName -like "*$($ver.Split('f')[0])*") { $c.Add((Join-Path $loc 'Editor\Unity.exe')) }
        }
    }
    foreach ($x in $c) { if ($x -and (Test-Path -LiteralPath $x)) { return $x } }
    return $null
}
$unity = Find-UnityExe $version
if (-not $unity) { Fail 3 "Unity $version not found (looked in the Hub default path, Hub config and the registry). Set `$env:UNITY_EXE to the full path of Unity.exe." }

# ---- run -----------------------------------------------------------------------------------------------------------
$stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
$out = Join-Path $root "Tools\autotest\out\$stamp"
New-Item -ItemType Directory -Force -Path $out | Out-Null
$unityLog = Join-Path $out 'unity.log'
Write-Host "Unity $version : $unity"
Write-Host "Script        : $scriptFile"
Write-Host "Mode          : $Mode"
Write-Host "Output        : $out"

function Wait-OrKill($proc, [int]$sec) {
    if ($proc.WaitForExit($sec * 1000)) { return $false }
    Write-Host "TIMEOUT after $sec s - killing process tree" -ForegroundColor Red
    & taskkill /PID $proc.Id /T /F | Out-Null
    Start-Sleep -Seconds 2
    return $true
}

$sw = [System.Diagnostics.Stopwatch]::StartNew()
$timedOut = $false
$unityExit = 0
if ($Mode -eq 'Player') {
    # The batch-mode editor does not render the Game view (screenshots hang), so the game runs as a Windows player.
    $exe = Join-Path $root 'Build\AutoTest\CleanState.exe'
    $marker = Join-Path $root 'Build\AutoTest\.built'   # Unity does not touch an unchanged exe, so staleness is judged by our own marker
    $stale = $Rebuild -or -not (Test-Path -LiteralPath $exe) -or -not (Test-Path -LiteralPath $marker)
    if (-not $stale) {
        $built = (Get-Item -LiteralPath $marker).LastWriteTimeUtc
        foreach ($d in 'Assets', 'Packages', 'ProjectSettings') {
            $newer = Get-ChildItem -LiteralPath (Join-Path $root $d) -Recurse -File -ErrorAction SilentlyContinue |
                Where-Object { $_.Extension -ne '.meta' -and $_.LastWriteTimeUtc -gt $built } | Select-Object -First 1
            if ($newer) { $stale = $true; Write-Host "Player is older than $($newer.FullName.Substring($root.Length + 1)) - rebuilding"; break }
        }
    }
    if ($stale) {
        $buildLog = Join-Path $out 'build.log'
        Write-Host 'Building the Windows player (Build\AutoTest) - a few minutes ...'
        $bargs = @('-batchmode', '-quit', '-projectPath', "`"$root`"", '-executeMethod', 'GS.EditorTools.AutoTest.BuildPlayer', '-logFile', "`"$buildLog`"")
        $bp = Start-Process -FilePath $unity -ArgumentList ($bargs -join ' ') -PassThru -WindowStyle Hidden
        $bt = Wait-OrKill $bp 1500
        if ($bt -or $bp.ExitCode -ne 0 -or -not (Test-Path -LiteralPath $exe)) {
            Write-Host "Player build FAILED (exit $($bp.ExitCode)). Last lines of $buildLog :" -ForegroundColor Red
            if (Test-Path -LiteralPath $buildLog) {
                Select-String -Path $buildLog -Pattern 'error CS|Error|Exception' -SimpleMatch:$false | Select-Object -First 15 | ForEach-Object { Write-Host "  | $($_.Line.Trim())" }
            }
            exit 1
        }
        Set-Content -LiteralPath $marker -Value (Get-Date -Format o)
        Write-Host ("Player built in {0:0} s" -f $sw.Elapsed.TotalSeconds)
    }
    $unityLog = Join-Path $out 'player.log'
    $pargs = @('-screen-width', $resW, '-screen-height', $resH, '-screen-fullscreen', 0, '-logFile', "`"$unityLog`"",
               '-autotest', "`"$scriptFile`"", '-autotest-out', "`"$out`"")
    $proc = Start-Process -FilePath $exe -ArgumentList ($pargs -join ' ') -PassThru
} else {
    # Batch-mode editor: no -quit (it would close the editor before play mode ran), no -nographics. Cannot take screenshots.
    $eargs = @('-batchmode', '-projectPath', "`"$root`"", '-executeMethod', 'GS.EditorTools.AutoTest.Run',
               '-logFile', "`"$unityLog`"", '-autotest', "`"$scriptFile`"", '-autotest-out', "`"$out`"")
    $proc = Start-Process -FilePath $unity -ArgumentList ($eargs -join ' ') -PassThru -WindowStyle Hidden
}
$timedOut = Wait-OrKill $proc $TimeoutSec
$sw.Stop()
$unityExit = if ($timedOut) { -1 } else { $proc.ExitCode }
# ---- log scan --------------------------------------------------------------------------------------------------------
$scanFail = $false
Write-Host ''
Write-Host "---- log scan ($unityLog) ----"
if (Test-Path -LiteralPath $unityLog) {
    foreach ($pat in 'error CS', 'Exception', 'NullReference', '[Error]') {
        $hits = @(Select-String -Path $unityLog -Pattern $pat -SimpleMatch -CaseSensitive | ForEach-Object { $_.Line.Trim() } | Select-Object -Unique)
        if ($hits.Count -eq 0) { Write-Host ("{0,-14} none" -f $pat); continue }
        Write-Host ("{0,-14} {1} distinct line(s)" -f $pat, $hits.Count) -ForegroundColor Yellow
        $hits | Select-Object -First 5 | ForEach-Object { Write-Host ("    " + $(if ($_.Length -gt 220) { $_.Substring(0, 220) + '...' } else { $_ })) }
        if ($pat -eq 'error CS') { $scanFail = $true }
    }
} else { Write-Host 'no Unity log was written' -ForegroundColor Red; $scanFail = $true }

# ---- report ----------------------------------------------------------------------------------------------------------
Write-Host ''
Write-Host '---- report ----'
$reportFile = Join-Path $out 'report.json'
$result = 1
if (Test-Path -LiteralPath $reportFile) {
    $rep = Get-Content -LiteralPath $reportFile -Raw | ConvertFrom-Json
    $steps = @($rep.steps)
    $bad = @($steps | Where-Object { -not $_.ok })
    Write-Host ("{0}: {1}   {2} steps ({3} failed), {4} s in game, {5}, {6}, game date {7}" -f $rep.name, $rep.result, $steps.Count, $bad.Count, $rep.durationSec, $rep.mode, $rep.resolution, $rep.date)
    Write-Host ("screenshots   : {0}" -f (@($rep.screenshots).Count))
    foreach ($s in @($rep.screenshots)) { Write-Host "    $(Join-Path $out $s)" }
    Write-Host ("log warnings  : {0}   command errors: {1}   logged errors/exceptions: {2}" -f $rep.warnings, @($rep.commandErrors).Count, @($rep.logErrors).Count)
    foreach ($f in @($rep.failures)) { Write-Host "  FAIL: $f" -ForegroundColor Red }
    $result = [int]$rep.exitCode
} else {
    Write-Host 'report.json was NOT written: the game never reached the end of the script.' -ForegroundColor Red
    $tail = if (Test-Path -LiteralPath $unityLog) { @(Get-Content -LiteralPath $unityLog -Tail 25) } else { @() }
    $tail | ForEach-Object { Write-Host "  | $_" }
}

if ($scanFail) { $result = 1 }
if ($timedOut -or $unityExit -ne 0) { $result = 1 }
Write-Host ''
$color = if ($result -eq 0) { 'Green' } else { 'Red' }
Write-Host ("AUTOTEST {0}  (unity exit {1}, {2:0} s wall)  -> {3}" -f $(if ($result -eq 0) { 'OK' } else { 'FAILED' }), $unityExit, $sw.Elapsed.TotalSeconds, $out) -ForegroundColor $color
exit $result

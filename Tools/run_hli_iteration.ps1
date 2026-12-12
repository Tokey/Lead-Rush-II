<#
.SYNOPSIS
  One HLI_2 iteration: visible 4-map FFA bot benchmark in Unity, then eval_hli_v2_sim.py against 4_Tokey_3hjH.

.DESCRIPTION
  Runs the same benchmark the Dec 7-9 loop used (Gemini iter1-21, Codex iter22-26):
  FFA, 2 HumanLike (Alpha) + 3 HumanFitted (Bravo), difficulty 3, 120 s per map, one Unity process per map
  (sequential, visible window). Before the first map it snapshots the bot profile and the bot code, so every
  score can be traced to the exact profile + code that produced it (Iter17's code was never saved).

  Outputs
    Logs/LR2_OldVsNew_<Tag>/M<i>_<map>/      bench captures + unity.log per map
    Logs/LR2_OldVsNew_Tel_<Tag>/Match0<i>/   telemetry (schema v5) per map
    Logs/LR2_HLI_SelfImprove/<Tag>_profile.json, <Tag>_code/*.cs, <Tag>_four_map_candidate.json, <Tag>_eval.txt
    Logs/LR2_HLI_SelfImprove/history.json    appended by the evaluator

  Close every Unity editor on this project first, and claim the UNITY line on AGENT_COORDINATION.md.
  Do not save scripts under Assets/ while it runs.

.EXAMPLE
  powershell -ExecutionPolicy Bypass -File Tools/run_hli_iteration.ps1 -Tag iter27 -IterNumber 27
  powershell -ExecutionPolicy Bypass -File Tools/run_hli_iteration.ps1 -Tag iter29 -IterNumber 29 -ProfileJson Logs/LR2_HLI_SelfImprove/candidates/iter29_profile.json
  (-ProfileJson installs that file as Data/Profiles/human_behavior_fit.json first; it stays installed afterwards.)
#>
param(
    [Parameter(Mandatory = $true)][string]$Tag,
    [int]$IterNumber = 0,
    [string[]]$Maps = @('LR2_Saltworks', 'LR2_Deadsector', 'LR2_Foundry', 'LR2_TestRange'),
    [int]$BenchSeconds = 120,
    [int]$DurationSeconds = 145,
    [string]$Archetypes = 'Alpha=HumanLike,Bravo=HumanFitted',
    [int]$AlphaCount = 2,
    [int]$BravoCount = 3,
    [int]$AlphaDiff = 3,
    [int]$BravoDiff = 3,
    [int]$MapTimeoutSeconds = 600,
    [string]$Unity = 'C:\Program Files\Unity\Hub\Editor\6000.5.0f1\Editor\Unity.exe',
    [string]$Python = '',   # empty: the 'py -3' launcher; or a python.exe with numpy and scipy
    [string]$ProfileJson = '',
    [switch]$SkipEval
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root

function Get-ProjectUnity {
    Get-CimInstance Win32_Process -Filter "Name='Unity.exe'" |
        Where-Object { $_.CommandLine -match 'LeadRush 2|LR2_ParallelWorker' }
}

if (Get-ProjectUnity) {
    throw 'A Unity process for this project is already running. Close it (or wait for the other agent) first.'
}

# Resolve the evaluator's python.exe once, before the 12-minute benchmark, and check it has numpy and scipy.
# (12-10: at the end of iter29 the 'py -3' launcher started an interactive Python instead of the script, so the
# evaluator never ran; calling python.exe directly avoids the launcher at evaluation time.)
$pyExe = $Python
if (-not $SkipEval) {
    if (-not $pyExe) { $pyExe = (& py -3 -c "import sys; print(sys.executable)" | Select-Object -First 1) }
    if (-not $pyExe -or -not (Test-Path -LiteralPath $pyExe)) { throw "No python.exe found for the evaluator (got '$pyExe'); pass -Python." }
    & $pyExe -c "import numpy, scipy" | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "$pyExe cannot import numpy and scipy; pass -Python." }
    Write-Output "[$(Get-Date -Format HH:mm:ss)] evaluator python: $pyExe"
}

$benchRoot = Join-Path $root "Logs\LR2_OldVsNew_$Tag"
$telRoot = Join-Path $root "Logs\LR2_OldVsNew_Tel_$Tag"
$hliDir = Join-Path $root 'Logs\LR2_HLI_SelfImprove'
foreach ($d in @($benchRoot, $telRoot, $hliDir)) { New-Item -ItemType Directory -Force -Path $d | Out-Null }

$activeProfile = Join-Path $root 'Data\Profiles\human_behavior_fit.json'
if ($ProfileJson) {
    $src = (Resolve-Path -LiteralPath $ProfileJson).Path
    Copy-Item -LiteralPath $src -Destination $activeProfile -Force
    Write-Host "[$(Get-Date -Format HH:mm:ss)] $Tag profile: installed $src as the active fit"
}

# Snapshot profile + bot code for this iteration.
Copy-Item -LiteralPath $activeProfile -Destination (Join-Path $hliDir "${Tag}_profile.json") -Force
$codeDir = Join-Path $hliDir "${Tag}_code"
New-Item -ItemType Directory -Force -Path $codeDir | Out-Null
foreach ($f in @('Assets\LR2\Runtime\AI\BotController.cs', 'Assets\LR2\Runtime\AI\TacticalBotBrain.cs',
                 'Assets\LR2\Runtime\AI\HumanBehaviorProfile.cs', 'Assets\LR2\Runtime\AI\BotPerception.cs',
                 'Assets\LR2\Runtime\AI\AdaptiveDifficultyTracker.cs', 'Assets\LR2\Runtime\World\ExperimentTelemetryRecorder.cs')) {
    Copy-Item -LiteralPath (Join-Path $root $f) -Destination $codeDir -Force
}

$started = Get-Date
$i = 0
$failed = @()
foreach ($map in $Maps) {
    $i++
    $out = Join-Path $benchRoot ("M{0}_{1}" -f $i, $map)
    $tel = Join-Path $telRoot ("Match{0:D2}" -f $i)
    New-Item -ItemType Directory -Force -Path $out | Out-Null
    New-Item -ItemType Directory -Force -Path $tel | Out-Null
    $relOut = $out.Substring($root.Length + 1)
    $relTel = $tel.Substring($root.Length + 1)
    $unityArgs = "-projectPath `"$root`" -screen-fullscreen 0 -screen-width 1120 -screen-height 630 " +
        "-executeMethod LR2.EditorTools.LR2SmokeTest.RunBatch -lr2Scene Assets/LR2/Scenes/$map.unity " +
        "-lr2AimBench -lr2BenchScene $map -lr2BenchSeconds $BenchSeconds -lr2Duration $DurationSeconds -lr2AutoExit " +
        "-lr2BenchMode FFA -lr2AlphaCount $AlphaCount -lr2BravoCount $BravoCount -lr2BenchArchetypes $Archetypes " +
        "-lr2AlphaDiff $AlphaDiff -lr2BravoDiff $BravoDiff -lr2OutDir $relOut -lr2TelemetryOut $relTel " +
        "-lr2NoPoses -lr2Quality Performant -lr2NoRayTracing -lr2LegacyLighting -lr2Sky Physical " +
        "-logFile $relOut\unity.log"
    $t0 = Get-Date
    $p = Start-Process -FilePath $Unity -ArgumentList $unityArgs -WindowStyle Normal -PassThru
    Write-Output ("[{0:HH:mm:ss}] {1} {2}: Unity pid {3}" -f $t0, $Tag, $map, $p.Id)
    if (-not $p.WaitForExit($MapTimeoutSeconds * 1000)) {
        Write-Output "  timeout after $MapTimeoutSeconds s: stopping pid $($p.Id)"
        Stop-Process -Id $p.Id -Force
        $failed += $map
    }
    # Child processes (asset import workers) can outlive the editor for a moment.
    $wait = 0
    while ((Get-ProjectUnity) -and $wait -lt 60) { Start-Sleep -Seconds 2; $wait += 2 }
    $meta = Get-ChildItem -Path $tel -Recurse -Filter 'Meta_*.json' -ErrorAction SilentlyContinue
    $ticks = Get-ChildItem -Path $tel -Recurse -Filter 'Ticks_*.csv' -ErrorAction SilentlyContinue
    $log = Join-Path $out 'unity.log'
    # Count thrown exceptions ("FooException: message" lines). Debug.Log stack traces contain
    # "System.Exception&" in UI Toolkit frames, which are not errors.
    $exc = 0
    if (Test-Path $log) { $exc = (Select-String -Path $log -Pattern '^[\w.]*Exception: ' -CaseSensitive | Measure-Object).Count }
    Write-Output ("  done in {0:N0} s, exit {1}, Meta files {2}, Ticks files {3}, exceptions thrown {4}" -f `
        ((Get-Date) - $t0).TotalSeconds, $p.ExitCode, ($meta | Measure-Object).Count, ($ticks | Measure-Object).Count, $exc)
    if (-not $meta) { $failed += $map }
}

Write-Output ("[{0:HH:mm:ss}] benchmark finished in {1:N1} min; maps without telemetry: {2}" -f (Get-Date), ((Get-Date) - $started).TotalMinutes, ($(if ($failed) { $failed -join ', ' } else { 'none' })))

if (-not $SkipEval) {
    $evalTxt = Join-Path $hliDir "${Tag}_eval.txt"
    # A line on stderr (a numpy warning, say) must not abort the evaluation: PowerShell 5.1 turns redirected native
    # stderr into an error record, which 'Stop' would make terminating. Judge the run by its exit code instead.
    $ErrorActionPreference = 'Continue'
    & $pyExe -u Tools/eval_hli_v2_sim.py --sim $telRoot --iter $IterNumber --history (Join-Path $hliDir 'history.json') --out-json (Join-Path $hliDir "${Tag}_four_map_candidate.json") 2>&1 |
        ForEach-Object { "$_" } | Tee-Object -Variable evalLines
    $evalExit = $LASTEXITCODE
    # Tee-Object -FilePath writes UTF-16 in PowerShell 5.1; save the log as UTF-8 so grep and Python read it as text.
    $evalLines | Set-Content -LiteralPath $evalTxt -Encoding UTF8
    $ErrorActionPreference = 'Stop'
    if ($evalExit -ne 0) { throw "evaluator exited with code $evalExit (see $evalTxt)" }
}

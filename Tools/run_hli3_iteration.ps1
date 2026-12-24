<#
.SYNOPSIS
  One HLI v3 iteration: a 4-map FFA bot benchmark in the PLAYER build (full frame rate, like the human sessions),
  then the HLI v3 evaluator against the human reference (5_Tokey_2aiA first, 4_Tokey_3hjH, 4_Tokey_Rq4f).

.DESCRIPTION
  Why the player and not the editor: the editor bench ran at ~42 frames/s, the human sessions at ~150. Bots update
  their aim once per frame, so a 42 fps bench is a different bot. The bench copy of the build
  (H:\Unity Projects\GitHub Repos\LeadRush 2\_Local\LR2_HLI_Bench) has its own Data\Profiles, so iterations never change the profile of the
  build the developer plays (H:\Unity Projects\Builds\Lead Rush 2).

  Per map: "Lead Rush II.exe" -lr2AimBench ... -lr2QuitOnDone (MediaDirector.ConfigureBenchSkirmish + BenchRun).
  FFA, 2 HumanLike (Alpha) + 3 HumanFitted = TOKEY FIT (Bravo), difficulty 3, 120 s per map.

  The bench plays the way the human recordings are played: the live gunplay flags are on (-LegacyGunplay turns them
  off), the picture is 21:9 (1720x720) as in the human recordings, and each map must come out in the same telemetry schema as the recordings.

  Outputs
    Logs\LR2_HLI3_Tel_<Tag>\Match0<i>\      telemetry (schema 7)
    Logs\LR2_HLI3_Bench_<Tag>\M<i>_<map>\   player.log + bench captures
    Logs\LR2_HLI_SelfImprove\<Tag>_profile.json, <Tag>_code\*.cs     exact profile + bot code of this iteration
    Logs\LR2_HLI_SelfImprove\<Tag>_hli3.json / .md                   evaluator output (also appended to hli3_history.json)

.EXAMPLE
  powershell -ExecutionPolicy Bypass -File Tools/run_hli3_iteration.ps1 -Tag v3i01
  powershell -ExecutionPolicy Bypass -File Tools/run_hli3_iteration.ps1 -Tag v3i02 -ProfileJson Logs/LR2_HLI_SelfImprove/candidates/v3i02_profile.json
#>
param(
    [Parameter(Mandatory = $true)][string]$Tag,
    [string[]]$Maps = @('LR2_Saltworks', 'LR2_Deadsector', 'LR2_Foundry', 'LR2_TestRange'),
    [int]$BenchSeconds = 120,
    [string]$Archetypes = 'Alpha=HumanLike,Bravo=HumanFitted',
    [int]$AlphaCount = 2,
    [int]$BravoCount = 3,
    [int]$AlphaDiff = 3,
    [int]$BravoDiff = 3,
    [int]$MapTimeoutSeconds = 420,
    [int]$AtOnce = 1,           # maps played at the same time; only as many as still reach the frame rate cap (compare the samples/s lines)
    [int]$Width = 1720,         # 21:9 like the human recordings (3440x1440): the log's visibility cone follows the shape of the picture
    [int]$Height = 720,
    [int]$FpsCap = 145,          # bots aim once a frame, so a faster machine is another bot: the player's recordings ran at 93 to 164, middle 145
    [double]$MinSampleHz = 75,   # normal runs sample 82-153 Hz per map (v3i17-v3i28); below this a run was slowed by other load
    [string]$Exe = 'H:\Unity Projects\GitHub Repos\LeadRush 2\_Local\LR2_HLI_Bench\Lead Rush II.exe',
    [string]$ProfileJson = '',
    [string]$Note = '',
    [int]$SchemaVersion = 7,     # the schema the human recordings are in; a bench build that writes another one is stale
    [switch]$GunplayV2,          # accepted so old command lines still run: the live gunplay is on by default now
    [switch]$LegacyGunplay,      # bench without the live gunplay flags
    [switch]$Window,             # open a game window; the default runs without one (same sampling, nothing on the desktop)
    [switch]$SkipEval
)

$ErrorActionPreference = 'Stop'
if ($GunplayV2 -and $LegacyGunplay) { throw 'Give -GunplayV2 or -LegacyGunplay, not both.' }
$gunplayFlags = if ($LegacyGunplay) { '' } else {
    ' -lr2RecoilV2 -lr2BodyMotion -lr2Organic -lr2BulletDrop -lr2ShotSeen -lr2Riser -lr2BareMuzzle -lr2Railing -lr2Shelters' +
    ' -lr2Breach -lr2Collapse -lr2GrenadeProps -lr2BreakV2 -lr2ScopeView -lr2HandShift' +
    ' -lr2LiveSenses -lr2CoverWear' +   # everything a person's match has; these two since 12-22: scores from before do not compare
    # since 12-24, scores from before do not compare either: movement, reload and gun at a wall as in play, bricks and falling pieces that hurt.
    # Not here on purpose: big event, dust simulation, blast site. The matches that a person records for the bot have none of them (plainWorld).
    ' -lr2BodyAnim -lr2GunAtWall -lr2Bricks -lr2DebrisDamage -lr2BentMetal -lr2LivingFall' +
    ' -lr2WallPaths'   # bots go through broken walls, as in play
}
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root
if (-not (Test-Path -LiteralPath $Exe)) { throw "Bench build not found: $Exe" }
if (Get-Process -Name 'Lead Rush II' -ErrorAction SilentlyContinue) { throw 'A Lead Rush II player is already running; close it first.' }

$pyExe = (& py -3 -c "import sys; print(sys.executable)" | Select-Object -First 1)
$buildDir = Split-Path -Parent $Exe
$benchProfile = Join-Path $buildDir 'Data\Profiles\human_behavior_fit.json'
New-Item -ItemType Directory -Force -Path (Split-Path -Parent $benchProfile) | Out-Null
if ($ProfileJson) {
    Copy-Item -LiteralPath (Resolve-Path -LiteralPath $ProfileJson).Path -Destination $benchProfile -Force
}
elseif (-not (Test-Path -LiteralPath $benchProfile)) {
    Copy-Item -LiteralPath (Join-Path $root 'Data\Profiles\human_behavior_fit.json') -Destination $benchProfile -Force
}

$benchRoot = Join-Path $root "Logs\LR2_HLI3_Bench_$Tag"
$telRoot = Join-Path $root "Logs\LR2_HLI3_Tel_$Tag"
$hliDir = Join-Path $root 'Logs\LR2_HLI_SelfImprove'
foreach ($d in @($benchRoot, $telRoot, $hliDir)) { New-Item -ItemType Directory -Force -Path $d | Out-Null }

# Snapshot the exact profile and bot code of this iteration.
Copy-Item -LiteralPath $benchProfile -Destination (Join-Path $hliDir "${Tag}_profile.json") -Force
$codeDir = Join-Path $hliDir "${Tag}_code"
New-Item -ItemType Directory -Force -Path $codeDir | Out-Null
foreach ($f in @('Assets\LR2\Runtime\AI\*.cs', 'Assets\LR2\Runtime\AI\LLM\*.cs', 'Assets\LR2\Runtime\World\ExperimentTelemetryRecorder.cs',
                 'Assets\LR2\Runtime\World\ExperimentTelemetryRecorder.Input.cs',
                 'Assets\LR2\Runtime\World\ExperimentTelemetryRecorder.Save.cs',
                 'Assets\LR2\Runtime\World\TelemetryStore.cs', 'Assets\LR2\Runtime\World\TelemetryMeta.cs')) {
    Copy-Item -Path (Join-Path $root $f) -Destination $codeDir -Force
}
$exeInfo = Get-Item -LiteralPath $Exe
"exe=$Exe`nexeWritten=$($exeInfo.LastWriteTime.ToString('s'))`ndataWritten=$((Get-Item (Join-Path $buildDir 'Lead Rush II_Data')).LastWriteTime.ToString('s'))`ngitHead=$(git rev-parse --short HEAD)`nwindow=${Width}x$Height`nfpsCap=$FpsCap`ngunplayFlags=$gunplayFlags`nnote=$Note" |
    Set-Content -LiteralPath (Join-Path $hliDir "${Tag}_build.txt") -Encoding UTF8

$started = Get-Date
$i = 0
$failed = @()
$slow = @()   # maps whose sample rate fell below MinSampleHz (outside load on the machine; see HLI_V3_METHOD.md, v3i29-v3i31)
$waiting = [System.Collections.Generic.Queue[string]]::new([string[]]$Maps)
$running = @()
while ($waiting.Count -gt 0 -or $running.Count -gt 0) {
    while ($waiting.Count -gt 0 -and $running.Count -lt $AtOnce) {
        $map = $waiting.Dequeue()
        $i++
        $out = Join-Path $benchRoot ("M{0}_{1}" -f $i, $map)
        $tel = Join-Path $telRoot ("Match{0:D2}" -f $i)
        New-Item -ItemType Directory -Force -Path $out | Out-Null
        New-Item -ItemType Directory -Force -Path $tel | Out-Null
        $args = $(if ($Window) { '' } else { '-batchmode ' }) + $(if ($AtOnce -ge 3) { '-job-worker-count 3 ' } else { '' }) + "-screen-fullscreen 0 -screen-width $Width -screen-height $Height " +
            "-lr2AimBench -lr2BenchScene $map -lr2BenchSeconds $BenchSeconds -lr2BenchMode FFA " +
            "-lr2AlphaCount $AlphaCount -lr2BravoCount $BravoCount -lr2BenchArchetypes $Archetypes " +
            "-lr2AlphaDiff $AlphaDiff -lr2BravoDiff $BravoDiff -lr2OutDir `"$out`" -lr2TelemetryOut `"$tel`" -lr2QuitOnDone -lr2NoCaptures -lr2NoPoses -lr2Mute " +
            "-lr2Quality Performant -lr2NoRayTracing -lr2LegacyLighting -lr2Sky Physical -lr2FpsCap $FpsCap$gunplayFlags " +
            "-logFile `"$out\player.log`""
        $t0 = Get-Date
        $p = Start-Process -FilePath $Exe -ArgumentList $args -WorkingDirectory $buildDir -PassThru
        Write-Output ("[{0:HH:mm:ss}] {1} {2}: player pid {3}" -f $t0, $Tag, $map, $p.Id)
        $null = $p.Handle        # keeps the exit code of a process that ends before it is asked
        $running += [pscustomobject]@{ map = $map; out = $out; tel = $tel; t0 = $t0; p = $p }
    }
    Start-Sleep -Milliseconds 500
    $done = @()
    foreach ($r in $running) {
        if ($r.p.HasExited) { $done += $r; continue }
        if (((Get-Date) - $r.t0).TotalSeconds -gt $MapTimeoutSeconds) {
            Write-Output "  $($r.map): timeout after $MapTimeoutSeconds s: stopping pid $($r.p.Id)"
            Stop-Process -Id $r.p.Id -Force
            $failed += $r.map
            $done += $r
        }
    }
    if ($done.Count -eq 0) { continue }
    $running = @($running | Where-Object { $done -notcontains $_ })
    Start-Sleep -Seconds 1
    foreach ($r in $done) {
        $map = $r.map; $out = $r.out; $tel = $r.tel; $t0 = $r.t0
        # only what this run wrote: a tag run again must not be judged by the files of the earlier run
        $meta = Get-ChildItem -Path $tel -Recurse -Filter 'Meta_*.json' -ErrorAction SilentlyContinue |
            Where-Object { $_.LastWriteTime -ge $t0 } | Sort-Object LastWriteTime -Descending | Select-Object -First 1
        $exc = (Select-String -Path "$out\player.log" -Pattern 'Exception' -SimpleMatch -ErrorAction SilentlyContinue | Measure-Object).Count
        if (-not $meta) { $failed += $map; Write-Output "  no telemetry for $map" }
        else {
            $m = Get-Content -LiteralPath $meta.FullName -Raw | ConvertFrom-Json
            if ([int]$m.schemaVersion -ne $SchemaVersion) {
                throw "$map was recorded in telemetry schema $($m.schemaVersion), not $SchemaVersion. Rebuild the bench copy of the player (or pass -SchemaVersion)."
            }
            # 12-21: the menu's saved lobby once replaced the bench's bots and added an idle player; such a bench measures nothing
            $bots = @($m.rules.skirmishBots)
            if (-not $m.rules.spectating -or $bots.Count -ne ($AlphaCount + $BravoCount)) {
                throw "$map was played by $($bots.Count) bots (spectating=$($m.rules.spectating)), not by the $($AlphaCount + $BravoCount) bots of this bench."
            }
            # an older copy of the player passes over a flag it does not know without a word: its bots see by other rules than in a person's match
            if (-not $LegacyGunplay -and $m.gunplayFlags.switches.'BotPerception.LiveSenses' -ne $true) {
                throw "$map was played by a copy of the player that does not know -lr2LiveSenses. Make a new bench copy from the present build."
            }
            # the same for the switches of 12-24. -lr2LivingFall and -lr2WallPaths are not written in the log; they are older than these.
            if (-not $LegacyGunplay) {
                $g = $m.gunplayFlags
                $off = @('LR2Anim.Legs', 'LR2GunAtWall.Enabled', 'CellWall.BricksOn', 'LR2BrickFall.DebrisHurts' | Where-Object { $g.switches.$_ -ne $true })
                if (-not ($g.bentMetal -gt 0)) { $off += 'bentMetal' }
                if ($off.Count -gt 0) { throw "$map ran without $($off -join ', '): the bench copy of the player is older than the bench flags. Make a new one from the present build." }
            }
            if ($m.completed -eq $false) { $failed += $map; Write-Output "  $map was saved unfinished ($($m.endReason)); the evaluator leaves it out" }
            Write-Output ("  {0}: {1:N0} s, {2:N1} samples/s, {3} ticks, {4} exceptions in player.log ({5:N1} min)" -f $map,
                $m.durationSeconds, $m.measuredSampleHz, $m.counts.ticks, $exc, ((Get-Date) - $t0).TotalMinutes)
            if ($m.measuredSampleHz -lt $MinSampleHz) {
                $slow += ("{0} {1:N1} Hz" -f $map, $m.measuredSampleHz)
                Write-Output ("  FRAME RATE WARNING: {0} sampled at {1:N1} Hz (below {2}); frame-rate-sensitive terms are not comparable" -f $map, $m.measuredSampleHz, $MinSampleHz)
            }
        }
    }
}
Write-Output ("[{0:HH:mm:ss}] bench finished in {1:N1} min; maps without telemetry: {2}" -f (Get-Date), ((Get-Date) - $started).TotalMinutes, ($failed -join ', '))

if (-not $SkipEval) {
    $ErrorActionPreference = 'Continue'
    & $pyExe -u -W ignore Tools/hli3_eval.py bench --tel $telRoot --tag $Tag --note "$Note" 2>&1 | ForEach-Object { "$_" } | Tee-Object -Variable evalLines
    $evalExit = $LASTEXITCODE
    $evalLines | Set-Content -LiteralPath (Join-Path $hliDir "${Tag}_hli3_eval.txt") -Encoding UTF8
    $ErrorActionPreference = 'Stop'
    if ($evalExit -ne 0) { throw "HLI v3 evaluator exited with code $evalExit" }
    if ($slow.Count -gt 0) {
        $w = "FRAME RATE WARNING: " + ($slow -join ', ') + " (below $MinSampleHz Hz). Rerun this tag on a quiet machine before comparing it."
        Write-Output $w; Add-Content -LiteralPath (Join-Path $hliDir "${Tag}_hli3_eval.txt") -Value $w -Encoding UTF8
    }
}

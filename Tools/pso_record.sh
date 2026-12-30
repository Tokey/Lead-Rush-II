#!/bin/bash
# B319: records the shader states that the game builds behind its loading bar, and writes the three lists in Assets/StreamingAssets.
# Needs a development build (LR2BuildPipeline.BuildWindowsPlayerBatch -lr2BuildDev -lr2BuildOut "<root>/_Local/LR2_dev/Lead Rush II.exe").
# Run it again when shaders, quality levels or effects changed much. About 25 minutes; opens game windows without sound.
# RAY TRACING must be on in the saved settings of this user, or the list highrt gets the states of high (the last lines tell).
#   bash Tools/pso_record.sh [seconds per match, default 60]
R="$(cd "$(dirname "$0")/.." && pwd -W 2>/dev/null || pwd)"; EXE="$R/_Local/LR2_dev/Lead Rush II.exe"; SEC=${1:-60}; OUT="$R/Logs/pso"
[ -f "$EXE" ] || { echo "no development build: $EXE"; exit 2; }
LIVE="-lr2Look -lr2WeaponFxV2 -lr2RecoilV2 -lr2BodyMotion -lr2BodyAnim -lr2Organic -lr2BulletDrop -lr2ShotSeen -lr2Breach -lr2Collapse -lr2BreakV2 -lr2LiveSenses -lr2CoverWear -lr2SoldierRim -lr2BentMetal -lr2Railing -lr2Levolution -lr2BlastSite -lr2NewFire -lr2DustSim -lr2Detail -lr2Bricks -lr2DebrisDamage -lr2LingerSmoke -lr2GroundHaze -lr2Shelters -lr2SandWear -lr2RunOff -lr2Puddles -lr2RainImpacts -lr2LensRain -lr2WetBoost -lr2Litter -lr2Cloth -lr2Glows -lr2Cookies -lr2ContactShadows -lr2Shafts -lr2Riser -lr2Streak -lr2Skew -lr2HitsV3 -lr2TracerV2 -lr2ScorchV2 -lr2BlastV2 -lr2GunDrops -lr2FloorBrass -lr2ShooterGlow -lr2LivingFall -lr2LandSky -lr2TriggerFinger -lr2AutoFocus -lr2SharpMarks -lr2Chat -lr2WholeGunDrop -lr2BareMuzzle -lr2BurnView -lr2DeathVision -lr2HandShift -lr2HudMotion -lr2ScopeView -lr2GunAtWall -lr2WallPaths -lr2GrenadeProps -lr2ReloadCap"
WIN="-screen-width 1720 -screen-height 720 -screen-fullscreen 0 -lr2Mute -lr2QuitOnDone"
busy() { tasklist 2>/dev/null | grep -qiE "Lead Rush II.exe|^Unity.exe"; }
one() { # <list> <map> <quality> [flags]: one match of robots on a map
  local set=$1 map=$2 q=$3; shift 3; local w="$OUT/${set}_$map"; mkdir -p "$w"; while busy; do sleep 2; done
  local log="$w/player.log"; [ -f "$log" ] && log="$w/player_2.log"   # a second run of a map keeps the first log; the states add up
  timeout $((SEC + 200)) "$EXE" -lr2AimBench -lr2BenchScene LR2_$map -lr2BenchSeconds $SEC -lr2BenchMode TeamDeathmatch -lr2AlphaCount 6 -lr2BravoCount 6 \
    -lr2BenchArchetypes Alpha=HumanFitted,Bravo=HumanFitted -lr2AlphaDiff 2 -lr2BravoDiff 2 -lr2OutDir "$w" -lr2TelemetryOut "$w/tel" -lr2NoCaptures $WIN \
    -lr2Quality $q -lr2PsoTrace -lr2PsoOut "$w/match.graphicsstate" $LIVE -lr2LevoAt $((SEC * 2 / 5)) "$@" -logFile "$log"
  echo "$set $map exit $? $(grep -c Exception "$log") exceptions, $(grep -oE 'saved: [0-9]+ states' "$log" | tail -1)"; }
eyes() { # <list> <quality> [flags]: the own soldier: scope, blast, storm, rain, death
  local set=$1 q=$2; shift 2; local w="$OUT/${set}_eyes"; mkdir -p "$w"; while busy; do sleep 2; done
  timeout 300 "$EXE" -lr2PresentDrive LR2_Saltworks -lr2PairShots -lr2StudySize 1720x720 -lr2PairParts glass,blast,rain,storm,dying -lr2OutDir "$w" $WIN \
    -lr2Quality $q -lr2PsoTrace -lr2PsoOut "$w/eyes.graphicsstate" $LIVE -lr2WetNow -lr2Duration 200 "$@" -logFile "$w/player.log"
  echo "$set eyes exit $? $(grep -c Exception "$w/player.log") exceptions, $(grep -oE 'saved: [0-9]+ states' "$w/player.log" | tail -1)"; }
rm -f "$OUT"/{medium,high,highrt}_*/*.graphicsstate "$OUT"/{medium,high,highrt}_*/player*.log
MAPS="Foundry Deadsector Saltworks TestRange"
# B426: Manhattan once it is baked (and in the development build)
[ -f "$R/Assets/LR2/Scenes/LR2_Manhattan.unity" ] && MAPS="$MAPS Manhattan"
for m in $MAPS; do one medium $m Balanced -lr2NoRayTracing; one high $m HighFidelity -lr2NoRayTracing; one highrt $m HighFidelity; done
one medium Foundry Performant -lr2NoRayTracing -lr2Upscaler STP
one high Saltworks HighFidelity -lr2NoRayTracing -lr2Upscaler DLSS -lr2Hdr 1
one highrt TestRange HighFidelity -lr2Upscaler DLSS -lr2Hdr 1
eyes medium Balanced -lr2NoRayTracing; eyes high HighFidelity -lr2NoRayTracing; eyes highrt HighFidelity -lr2Hdr 1
for set in medium high highrt; do
  py -3 -X utf8 "$R/Tools/pso_states.py" --merge "$R/Assets/StreamingAssets/LR2_PSO_Direct3D12_$set.graphicsstate" "$OUT/${set}"_*/*.graphicsstate | tail -2; done

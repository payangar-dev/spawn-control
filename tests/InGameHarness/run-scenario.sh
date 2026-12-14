#!/usr/bin/env bash
# Runs one in-game scenario on a Thunderstore Mod Manager profile, unattended, then puts the profile back.
#
#   tests/InGameHarness/run-scenario.sh <scenario dir> [profile name]
#
# The scenario dir holds scenario.json and, optionally, spawn-control.json (the SpawnControl config to test).
# The script only ADDS files to the profile and refuses to run if one of them already exists. Once the game has
# exited, it removes every file it added, plus the ones the mod, the game and other mods wrote for the harness
# (discovery file, files named after the harness save). Every path added or removed is appended to
# runs/paths.txt. The game log is copied to runs/<time>-<scenario>.log and the mod's discovery file to
# runs/last-discovery.json. Windows only (Git Bash): it drives steam.exe and tasklist.
set -euo pipefail

here="$(cd "$(dirname "$0")" && pwd)"
repo="$(cd "$here/../.." && pwd)"
scenario_dir="$(cd "$1" && pwd)"
scenario="$(basename "$scenario_dir")"
profile_name="${2:-v81 - immersion}"
profile="$APPDATA/Thunderstore Mod Manager/DataFolder/LethalCompany/profiles/$profile_name"
bepinex="$profile/BepInEx"
saves="$USERPROFILE/AppData/LocalLow/ZeekerssRBLX/Lethal Company"
dotnet="${DOTNET:-C:/Program Files/dotnet/dotnet}"
game_exe="Lethal Company.exe"
hang_minutes="${HANG_MINUTES:-10}"
max_minutes="${MAX_MINUTES:-45}"
runs="$here/runs"
paths_log="$runs/paths.txt"
mkdir -p "$runs"

log() { echo "[run-scenario] $*"; }
game_running() { tasklist //FI "IMAGENAME eq $game_exe" //NH 2>/dev/null | grep -qi "lethal company"; }

[ -f "$scenario_dir/scenario.json" ] || { log "no scenario.json in $scenario_dir"; exit 2; }
[ -d "$bepinex/plugins" ] || { log "profile not found: $profile"; exit 2; }
if game_running; then log "the game is running: close it first"; exit 2; fi

"$dotnet" build "$repo/src/SpawnControl/SpawnControl.csproj" -c Release -nologo -v q
"$dotnet" build "$here/InGameHarness.csproj" -c Release -nologo -v q
mod_bin="$repo/src/SpawnControl/bin/Release/netstandard2.1"
harness_bin="$here/bin/Release/netstandard2.1"

plugin_dir="$bepinex/plugins/payangar-SpawnControl"
harness_dir="$bepinex/plugins/payangar-SpawnControlHarness"
cfg="$bepinex/config/payangar.spawncontrol.cfg"
json="$bepinex/config/spawn-control.json"
discovery="$bepinex/config/spawn-control.discovery.json"
added=()

add_file() { # source destination
  if [ -e "$2" ]; then log "refusing to overwrite $2"; exit 3; fi
  mkdir -p "$(dirname "$2")"
  cp "$1" "$2"
  added+=("$2")
  echo "$(date -Iseconds) added $2" >> "$paths_log"
}

remove_added() {
  if game_running; then log "the game is still running, not touching the profile"; return 1; fi
  [ -f "$discovery" ] && cp "$discovery" "$runs/last-discovery.json"
  local extra=("$discovery")
  # Files the game and the mods write for the harness save, named after it.
  # Some mods save per save file in the profile's config folder (Y4NGZ's employee file and ammo reserve).
  while IFS= read -r -d '' f; do extra+=("$f"); done < <(find "$saves" "$bepinex/config" -name '*SpawnControlHarness*' -print0 2>/dev/null)
  for f in "${added[@]}" "${extra[@]}"; do
    if [ -e "$f" ]; then
      rm -f "$f"
      echo "$(date -Iseconds) removed $f" >> "$paths_log"
    fi
  done
  rmdir "$plugin_dir" "$harness_dir" 2>/dev/null || true
  for d in "$plugin_dir" "$harness_dir"; do [ -e "$d" ] && log "left behind: $d"; done
  return 0
}

for existing in "$plugin_dir" "$harness_dir" "$cfg" "$json" "$discovery"; do
  if [ -e "$existing" ]; then log "already in the profile, refusing to run: $existing"; exit 3; fi
done
# Set before the first file is added, so a failure while adding still leaves the profile as it was.
trap 'remove_added || true' EXIT

add_file "$mod_bin/SpawnControl.dll" "$plugin_dir/SpawnControl.dll"
add_file "$mod_bin/SpawnControl.Core.dll" "$plugin_dir/SpawnControl.Core.dll"
add_file "$harness_bin/SpawnControl.InGameHarness.dll" "$harness_dir/SpawnControl.InGameHarness.dll"
add_file "$scenario_dir/scenario.json" "$harness_dir/scenario.json"
tmp_cfg="$(mktemp)"
printf '[General]\n\nEnabled = true\n\nDebugLogging = true\n\nConfigFile = spawn-control.json\n' > "$tmp_cfg"
add_file "$tmp_cfg" "$cfg"
rm -f "$tmp_cfg"
if [ -f "$scenario_dir/spawn-control.json" ]; then add_file "$scenario_dir/spawn-control.json" "$json"; fi

steam="$(reg query 'HKCU\Software\Valve\Steam' //v SteamExe | awk -F'REG_SZ' '/SteamExe/ {gsub(/^[ \t]+/, "", $2); print $2}')"
preloader="$(cygpath -w "$bepinex/core/BepInEx.Preloader.dll")"
log_file="$bepinex/LogOutput.log"
log "launching $scenario with $steam"
"$steam" -applaunch 1966720 --doorstop-enabled true --doorstop-target-assembly "$preloader" &

started=$(date +%s)
until game_running; do
  if (( $(date +%s) - started > 300 )); then log "the game did not start within 5 minutes"; exit 4; fi
  sleep 5
done
log "game started"
while game_running; do
  now=$(date +%s)
  last=$(stat -c %Y "$log_file" 2>/dev/null || echo "$now")
  (( last < started )) && last=$started
  if (( now - last > hang_minutes * 60 )) || (( now - started > max_minutes * 60 )); then
    log "no progress for $hang_minutes minutes or over $max_minutes minutes: killing the game"
    taskkill //F //IM "$game_exe" > /dev/null || true
    sleep 10
    break
  fi
  sleep 15
done
sleep 5

stamp="$(date +%Y%m%d-%H%M%S)"
cp "$log_file" "$runs/$stamp-$scenario.log"
log "log copied to runs/$stamp-$scenario.log"
run_log="$runs/$stamp-$scenario.log"
grep -a "\[HARNESS\] \(FAIL\|INFO DONE\)" "$run_log" || true
# SpawnControl loads before the harness: errors it logs at startup only show in the log itself.
grep -a "\[\(Error\|Fatal\) *:SpawnControl\]" "$run_log" || true
passed=$(grep -ac '\[HARNESS\] PASS' "$run_log" || true)
failed=$(grep -ac '\[HARNESS\] FAIL' "$run_log" || true)
errors=$(grep -ac "\[\(Error\|Fatal\) *:SpawnControl\]" "$run_log" || true)
finished=$(grep -ac '\[HARNESS\] INFO DONE' "$run_log" || true)
log "$passed PASS, $failed FAIL, $errors SpawnControl error(s)$([ "$finished" -gt 0 ] || echo ', scenario not finished')"
[ "$failed" -eq 0 ] && [ "$errors" -eq 0 ] && [ "$finished" -gt 0 ]

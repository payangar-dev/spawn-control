#!/usr/bin/env bash
# Runs in-game scenarios on a profile that may already have SpawnControl installed, and puts the profile and the
# game's LocalLow folder back exactly as they were.
#
#   tests/InGameHarness/run-guarded.sh <snapshot dir> <scenario dir>...
#
# PROFILE_NAME selects the profile (default "v81 - immersion"). Before the first launch: full copy of the profile and
# of LocalLow with a manifest (profile-snapshot.py take), then the SpawnControl files run-scenario.sh refuses to
# overwrite are taken out (they are in the copy). Each scenario then runs through run-scenario.sh. On exit, even after a
# failure: every file put back from the copy, every file added since deleted, and both folders compared with the
# manifest (size, date, MD5). Exit status: 0 when every scenario passed, 1 when one failed, 3 when the profile or
# LocalLow differs from the snapshot after the restore. Windows only (Git Bash).
set -uo pipefail

here="$(cd "$(dirname "$0")" && pwd)"
[ $# -ge 2 ] || { echo "[run-guarded] usage: $0 <snapshot dir> <scenario dir>..."; exit 2; }
snapshot="$1"
shift
profile_name="${PROFILE_NAME:-v81 - immersion}"
bepinex="$APPDATA/Thunderstore Mod Manager/DataFolder/LethalCompany/profiles/$profile_name/BepInEx"
helper="$(cygpath -w "$here/profile-snapshot.py")"
snapshot_w="$(cygpath -w "$snapshot")"

log() { echo "[run-guarded] $*"; }
game_running() { tasklist //FI "IMAGENAME eq Lethal Company.exe" //NH 2>/dev/null | grep -qi "lethal company"; }

if game_running; then log "the game is running: close it first"; exit 2; fi
[ -e "$snapshot" ] && { log "snapshot dir already exists: $snapshot"; exit 2; }

python "$helper" take "$snapshot_w" "$profile_name" || { log "snapshot failed, nothing changed"; exit 2; }

put_back() {
  local status=$?
  if game_running; then log "the game is still running: profile NOT restored, run: python $helper restore $snapshot_w"; exit 3; fi
  python "$helper" restore "$snapshot_w" "$profile_name"
  if python "$helper" verify "$snapshot_w" "$profile_name"; then
    log "profile and LocalLow identical to the snapshot"
    exit "$status"
  fi
  log "DIFFERENCES remain after the restore (listed above)"
  exit 3
}
trap put_back EXIT

for path in "$bepinex/plugins/payangar-SpawnControl" "$bepinex/plugins/payangar-SpawnControlHarness" \
  "$bepinex/config/payangar.spawncontrol.cfg" "$bepinex/config/spawn-control.json" "$bepinex/config/spawn-control.discovery.json"; do
  if [ -e "$path" ]; then rm -rf "$path"; log "taken out for the runs (kept in the snapshot): $path"; fi
done

status=0
for scenario in "$@"; do
  "$here/run-scenario.sh" "$scenario" "$profile_name" || status=1
done
exit $status

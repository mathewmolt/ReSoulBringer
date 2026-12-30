#!/usr/bin/env bash
# Keeps a copy of everything a playtest leaves behind, for later analysis (docs/playlog.md "Archive"):
# the play log (current, .1 and playlog-archive/), crash reports, options.ini, and every save slot changed since the
# last archive. Saves are copied, never moved.
#
#   scripts/playtest-archive.sh            # -> <user data>/ReSoulBringer/playtests/<time>/
#
# The archive holds original-derived save data: it stays in the user data folder, outside the repo.
set -euo pipefail
data=${XDG_DATA_HOME:-$HOME/.local/share}/ReSoulBringer
[ -d "${data%/*}/soulbringer-rebuild" ] && data=${data%/*}/soulbringer-rebuild   # the earlier name, as PlayerFolder
[[ -n ${SB_OPTIONS_FILE:-} ]] && data=$(dirname "$SB_OPTIONS_FILE")
saves=${SB_SAVE_DIR:-$data/save}
root=$data/playtests
stamp=$(date +%Y%m%d-%H%M%S)
out=$root/$stamp
mkdir -p "$out/save"
last=$root/.last
for f in "$data"/playlog.jsonl "$data"/playlog.jsonl.1 "$data"/options.ini "$data"/crash-*.txt; do
  [[ -e $f ]] && cp -p "$f" "$out/"
done
[[ -d $data/playlog-archive ]] && cp -rp "$data/playlog-archive" "$out/"
n=0
if [[ -d $saves ]]; then
  for d in "$saves"/save*/; do
    d=${d%/}
    if [[ ! -e $last || -n $(find "$d" -newer "$last" -print -quit) ]]; then
      cp -rp "$d" "$out/save/"; n=$((n + 1))
    fi
  done
  for f in "$saves"/*.dat; do [[ -e $f ]] && cp -p "$f" "$out/save/"; done
fi
git -C "$(dirname "$0")/.." rev-parse --short HEAD > "$out/rebuild-commit.txt" 2>/dev/null || true
touch "$last"
echo "playtest archive: $out ($n save slot(s) changed since the last archive)"

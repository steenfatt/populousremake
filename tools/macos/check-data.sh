#!/bin/bash
set -euo pipefail
if [[ $# != 1 || ! -d "$1" ]]; then
  echo 'Usage: bash check-data.sh "/path/to/updated/GOG/Populous 3"' >&2
  exit 2
fi
ROOT="$(cd "$1" && pwd)"
required=(
  levels/levl2001.dat levels/levl2023.dat levels/levl2023.hdr
  data/framestarts.json data/frames.json data/elements.json
  data/hspr0-0.dat data/hfx0-0.dat data/pal0-u.dat data/al0-u.dat
  data/point0-0.dat data/watdisp.dat data/bigf0-u.dat data/disp0-u.dat
  data/cliff0-u.dat data/fade0-u.dat data/bl320-u.dat
  objects/objs0-0.dat objects/facs0-0.dat objects/pnts0-0.dat
  Sound/sounds.txt
)
missing=0
for f in "${required[@]}"; do
  if [[ ! -s "$ROOT/$f" ]]; then echo "Missing: $f"; missing=$((missing+1)); fi
done
# Same baseline presence check as GameInstallation.cs.
for ext in wav ogg; do
  found=false
  for f in "$ROOT"/Sound/*."$ext"; do
    if [[ -f "$f" ]]; then found=true; break; fi
  done
  if ! $found; then echo "Missing: Sound/*.$ext"; missing=$((missing+1)); fi
done
# Upstream reads this name in both lower- and upper-case in different classes.
# A normal case-insensitive APFS volume is recommended; the source is unchanged.
if [[ -f "$ROOT/data/hspr0-0.dat" && ! -f "$ROOT/data/HSPR0-0.DAT" ]]; then
  echo "Warning: use a case-insensitive APFS volume for the data folder (upstream uses mixed-case file names)."
  missing=$((missing+1))
fi
if ((missing)); then
  echo "Data check failed ($missing issue(s)). Install the GOG game and Enhanced Edition 1.5 build 4752 into the SAME folder."
  exit 1
fi
echo "Required startup files and WAV/OGG banks found. This is a presence check, not an actual game launch."
echo "$ROOT"

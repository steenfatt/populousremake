#!/bin/bash
# Import locally owned installers. Neither installer is executed or downloaded.
set -euo pipefail

HERE="$(cd "$(dirname "$0")" && pwd)"
if [[ $# != 3 || ! -f "$1" || ! -f "$2" ]]; then
  echo 'Usage: bash import-data.sh "/path/GOG-setup.exe" "/path/Enhanced-Edition.exe" "/path/new-game-folder"' >&2
  exit 2
fi
GOG="$(cd "$(dirname "$1")" && pwd)/$(basename "$1")"
PATCH="$(cd "$(dirname "$2")" && pwd)/$(basename "$2")"
[[ "$GOG" != "$PATCH" ]] || { echo "Use the two different installers." >&2; exit 2; }
EXTRACTOR="${INNOEXTRACT:-innoextract}"
command -v "$EXTRACTOR" >/dev/null || {
  echo "Install the recent innoextract (1.13.0 or later), e.g. nami install innoextract." >&2
  exit 2
}
[[ ! -e "$3" && ! -L "$3" ]] || { echo "Target already exists; nothing overwritten." >&2; exit 2; }
mkdir -p "$(dirname "$3")"
OUT="$(cd "$(dirname "$3")" && pwd)/$(basename "$3")"
STAGE="$(mktemp -d "$(dirname "$OUT")/.populous-import.XXXXXX")"
cleanup() { rm -rf -- "$STAGE"; }
trap cleanup EXIT
trap 'exit 130' INT
trap 'exit 143' TERM
mkdir "$STAGE/original" "$STAGE/patch" "$STAGE/merged"

# A case-insensitive filesystem is required by the current game's asset readers.
: > "$STAGE/CaseTest"
if [[ ! -e "$STAGE/casetest" && "${POPULOUS_ALLOW_CASE_SENSITIVE:-0}" != 1 ]]; then
  echo "Use a case-insensitive volume (standard macOS APFS). Nothing imported." >&2
  exit 2
fi
rm "$STAGE/CaseTest"

DIRS=(data levels objects Sound language rddata levluw Scripts)
gog_flags=()
patch_flags=()
for d in "${DIRS[@]}"; do
  gog_flags+=(--include "$d")
  patch_flags+=(--include "/app/$d")
done
echo "Reading GOG data (no Windows runtime)..."
"$EXTRACTOR" --gog --extract --output-dir "$STAGE/original" "${gog_flags[@]}" -- "$GOG"
echo "Reading Enhanced Edition data (app directory only)..."
"$EXTRACTOR" --extract --output-dir "$STAGE/patch" "${patch_flags[@]}" -- "$PATCH"
ORIGINAL=""
for candidate in "$STAGE/original" "$STAGE/original/app"; do
  if [[ -s "$candidate/levels/levl2001.dat" ]]; then ORIGINAL="$candidate"; break; fi
done
[[ -n "$ORIGINAL" ]] || { echo "GOG level data not found in either output layout." >&2; exit 1; }
PATCHROOT="$STAGE/patch/app"
[[ -s "$PATCHROOT/data/framestarts.json" && -s "$PATCHROOT/data/frames.json" && -s "$PATCHROOT/data/elements.json" ]] || {
  echo "Enhanced Edition app/data JSON files missing. Check installer version and extraction." >&2; exit 1;
}

# Merge the original directories, then overlay the Enhanced Edition copies.
# cp overlays every patch file, including same-size and same-time files.
for root in "$ORIGINAL" "$PATCHROOT"; do
  for d in "${DIRS[@]}"; do
    if [[ -d "$root/$d" ]]; then
      mkdir -p "$STAGE/merged/$d"
      cp -R "$root/$d/." "$STAGE/merged/$d/"
    fi
  done
done
bash "$HERE/check-data.sh" "$STAGE/merged"
[[ ! -e "$OUT" && ! -L "$OUT" ]] || { echo "Target appeared during import. Nothing overwritten." >&2; exit 2; }
# Reserve the new destination atomically. Never merge into a pre-existing directory.
mkdir "$OUT"
for d in "${DIRS[@]}"; do
  if [[ -d "$STAGE/merged/$d" ]]; then mv "$STAGE/merged/$d" "$OUT/$d"; fi
done
echo "Imported game data: $OUT"
echo "Choose this folder in Populous Remake. No EXE or DLL was needed."

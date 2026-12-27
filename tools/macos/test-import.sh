#!/bin/bash
# Test the merge and validation without copyrighted game assets or real installers.
set -euo pipefail
HERE="$(cd "$(dirname "$0")" && pwd)"
TEST="$(mktemp -d)"
trap 'rm -rf -- "$TEST"' EXIT
touch "$TEST/gog.exe" "$TEST/patch.exe"
cat > "$TEST/innoextract" <<'STUB'
#!/bin/bash
set -euo pipefail
out=""
while (($#)); do
    case "$1" in
        --output-dir) out="$2"; shift 2;;
        --include) shift 2;;
        --) shift; break;;
        *) shift;;
    esac
done
[[ -d "$out" ]]
if [[ "$1" == *gog.exe ]]; then
    for f in levels/levl2001.dat levels/levl2023.dat levels/levl2023.hdr \
        data/hspr0-0.dat data/HSPR0-0.DAT data/hfx0-0.dat data/pal0-u.dat \
        data/al0-u.dat data/point0-0.dat data/watdisp.dat data/bigf0-u.dat \
        data/disp0-u.dat data/cliff0-u.dat data/fade0-u.dat data/bl320-u.dat \
        objects/objs0-0.dat objects/facs0-0.dat objects/pnts0-0.dat; do
        mkdir -p "$out/$(dirname "$f")"
        echo original > "$out/$f"
    done
else
    files=(data/framestarts.json data/frames.json data/elements.json
           data/pal0-u.dat Sound/sounds.txt Sound/fixture.wav)
    [[ "${MISSING_AUDIO:-0}" == 1 ]] || files+=(Sound/fixture.ogg)
    for f in "${files[@]}"; do
        mkdir -p "$out/app/$(dirname "$f")"
        echo patch > "$out/app/$f"
    done
fi
STUB
chmod +x "$TEST/innoextract"
export INNOEXTRACT="$TEST/innoextract" POPULOUS_ALLOW_CASE_SENSITIVE=1
bash "$HERE/import-data.sh" "$TEST/gog.exe" "$TEST/patch.exe" "$TEST/output with spaces"
grep -qx patch "$TEST/output with spaces/data/pal0-u.dat"
grep -qx original "$TEST/output with spaces/levels/levl2001.dat"
if bash "$HERE/import-data.sh" "$TEST/gog.exe" "$TEST/patch.exe" "$TEST/output with spaces"; then
    echo "Failure: existing target was accepted." >&2; exit 1
fi
if MISSING_AUDIO=1 bash "$HERE/import-data.sh" "$TEST/gog.exe" "$TEST/patch.exe" "$TEST/missing-audio"; then
    echo "Failure: missing audio was accepted." >&2; exit 1
fi
[[ ! -e "$TEST/missing-audio" ]]
echo "macOS import fixture checks passed."

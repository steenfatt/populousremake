#!/bin/bash
set -euo pipefail

HERE="$(cd "$(dirname "$0")" && pwd)"
ROOT="$(cd "$HERE/../.." && pwd)"
VERSION="$(sed -n 's/^m_EditorVersion: //p' "$ROOT/game/ProjectSettings/ProjectVersion.txt" | tr -d '\r')"
UNITY="${UNITY_EDITOR:-/Applications/Unity/Hub/Editor/$VERSION/Unity.app/Contents/MacOS/Unity}"
[[ "$(uname -s)" == Darwin ]] || { echo "Native Mac build requires macOS." >&2; exit 2; }
[[ -x "$UNITY" ]] || {
  echo "Install Unity $VERSION, or set UNITY_EDITOR to its executable." >&2
  exit 2
}
case "${POPULOUS_MAC_ARCH:-$(uname -m)}" in
  arm64) ARCH=arm64;;
  x86_64|x64) ARCH=x64;;
  universal) ARCH=universal;;
  *) echo "Unsupported CPU architecture." >&2; exit 2;;
esac

mkdir -p "$ROOT/output"
OUT="$(mktemp -d "$ROOT/output/macos.XXXXXX")"
APP="$OUT/PopulousRemake.app"
LOG="$OUT/unity.log"
echo "Building Mac $ARCH. Log: $LOG"
if ! "$UNITY" -batchmode -quit -projectPath "$ROOT/game" \
      -buildTarget StandaloneOSX -executeMethod PopulousRemake.Editor.MacRemakeBuild.Build \
      -macOutput "$APP" -macArchitecture "$ARCH" -logFile "$LOG"; then
  echo "Build failed. See $LOG." >&2
  exit 1
fi
[[ -d "$APP/Contents/MacOS" && -f "$APP/Contents/Info.plist" ]] || {
  echo "Unity did not create an app. See $LOG." >&2; exit 1;
}
BINARY_NAME="$(/usr/libexec/PlistBuddy -c 'Print CFBundleExecutable' "$APP/Contents/Info.plist")"
BINARY="$APP/Contents/MacOS/$BINARY_NAME"
[[ -x "$BINARY" ]] || { echo "Missing executable: $BINARY" >&2; exit 1; }
file "$BINARY"
ACTUAL="$(lipo -archs "$BINARY")"
echo "Actual architecture: $ACTUAL"
case "$ARCH" in
  arm64) [[ "$ACTUAL" == *arm64* ]] || exit 1;;
  x64) [[ "$ACTUAL" == *x86_64* ]] || exit 1;;
  universal) [[ "$ACTUAL" == *arm64* && "$ACTUAL" == *x86_64* ]] || exit 1;;
esac
echo "App built: $APP"
echo "Start it and choose your updated GOG game data folder."

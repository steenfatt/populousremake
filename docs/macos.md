# Experimental macOS build

This is a native Unity player. It reads game data locally and does not execute
the original Windows executable. The Windows build and release pipeline are
unchanged. No game data is included in this repository or the macOS build.

## Requirements

- A macOS computer; Apple Silicon is the tested architecture.
- The Unity Editor version in `game/ProjectSettings/ProjectVersion.txt`, with
  macOS standalone (Mono) build support and an active Unity license. Use Unity
  Hub or the [Unity CLI](https://docs.unity.com/en-us/unity-cli/use-unity-cli)
  to install the Editor. For a first local build, an eligible Unity Personal
  license is enough.
- Your own GOG offline installer for Populous: The Beginning and the
  [Enhanced Edition 1.5 update](https://www.populous3.info/) (build 4752).
  An already installed and updated game directory also works.
- [innoextract 1.13.0](https://github.com/crazy-max/innoextract/releases/tag/v1.13.0)
  or newer for direct extraction. The older 1.9 version cannot read this
  Enhanced Edition installer (Inno Setup 6.7.0).
- A case-insensitive filesystem, the usual macOS APFS configuration, because
  some of the original asset readers use mixed-case file names.

## Import your own game files

If you already have both installers applied to the same folder, skip the
import and run the data check against that folder. Otherwise, from the
repository root:

```bash
bash tools/macos/import-data.sh "/path/to/setup_populous.exe" "/path/to/pop3-build-4752.exe" "$HOME/Games/Populous 3"
```

The target directory must not exist. The script extracts the game-data
directories from GOG, overlays the Enhanced Edition copies from its
`app/` directory, checks for required files, and moves the result to the
new directory. Neither EXE runs. Installers, Windows executables and
libraries are not copied into the destination. For a multipart GOG installer,
keep your own matching BIN files next to its EXE.

Use `INNOEXTRACT=/path/to/innoextract` if an older installation appears
first in your PATH. The manual check is:

```bash
bash tools/macos/check-data.sh "$HOME/Games/Populous 3"
```

This checks for file presence, not the contents or provenance of the assets.
Keep your game data and installers outside the source tree.

## Build and run

```bash
bash tools/macos/build.sh
```

The build script invokes Unity in batch mode, uses the Mono scripting
backend and Metal, and defaults to the host architecture. It writes the
app and log into a new ignored `output/macos.*` directory. No previous
build is overwritten. For local testing with a differently installed or
newer editor, override `UNITY_EDITOR` with its executable path. A newer
Editor may upgrade project files: do not include incidental Unity version
or settings changes in the pull request.

Optional architecture override: `POPULOUS_MAC_ARCH=universal` or
`POPULOUS_MAC_ARCH=x64`. These configurations have not been tested.

Open the resulting app and choose the imported data folder, or run:

```bash
open "/path/to/PopulousRemake.app" --args --game-dir "$HOME/Games/Populous 3"
```

The player also looks for `~/Library/Application Support/Populous Remake/enhanced`,
`~/Games/Populous 3` and `~/Documents/Populous 3`. Existing Windows registry
discovery remains Windows-only. This is a local development build, not a
signed/notarized distribution.

## Validation

- Linux .NET 10: installation checks, offline simulation, Skirmish, and the
  eight-client loopback/rejoin/save/rematch suite passed for the port.
- The macOS runtime patch was built with Unity 6000.7.1f1 on Apple Silicon;
  the generated Mach-O was confirmed as arm64. The user reported the imported
  game runs successfully.
- The repository's declared Editor version, Intel and universal builds,
  detailed gameplay/graphics/audio/save/network testing on macOS, and
  Windows runtime regression testing remain to be verified separately.

See [development](development.md) for the automated simulation checks and
the Windows release workflow. See [game data and credits](credits.md) for
asset provenance. Do not include game data, installers, logs, saved games, or
Unity-generated files in the pull request.

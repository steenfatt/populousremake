# Build from source

[Install the Windows patch](../README.md#install-on-windows-64-bit) · [Game data and credits](credits.md)

The [Unity project](../game) lives in `game`. The [simulation](../game/Assets/Populous/Simulation) and [multiplayer code](../game/Assets/Populous/Multiplayer) can also run in a standalone test program. Run the PowerShell examples from the repository root.

For the experimental native macOS player, see [macOS build and data setup](macos.md).

## Build the Windows player

Install **Python 3.11 or newer** and the Unity Editor version in [ProjectVersion.txt](../game/ProjectSettings/ProjectVersion.txt) with Windows x64 Mono support. The current build uses **6000.3.30f1**. For interactive development, open the `game` folder in Unity Hub.

Set `$editor` to your Unity executable and `$installed` to the folder with the [GOG game and Enhanced Edition](../README.md#install-on-windows-64-bit). The following command builds the player and Windows ZIP together. Omit `--installed $installed` if you only want a build without the local data comparison.

```powershell
$editor = "C:\Program Files\Unity\Hub\Editor\6000.3.30f1\Editor\Unity.exe"
$installed = 'C:\GOG Games\Populous 3'
$build = (New-Item -ItemType Directory -Path ".\output\build-$([guid]::NewGuid())").FullName
$player = Join-Path $build 'player'
$zip = Join-Path $build 'PopulousRemake-Windows-x64.zip'
python -m venv .venv
$python = '.\.venv\Scripts\python.exe'
& $python -m pip install -r .\tools\release-requirements.txt
& $python .\tools\release.py $player $zip --editor $editor --installed $installed
if ($LASTEXITCODE -ne 0) { throw "Build or packaging failed. See the output and $player\unity.log" }
```

The build uses a temporary project copy and maps the compiler’s local debug path to a relative one. The editor project stays untouched. To test your installation, run `& "$player\PopulousRemake.exe" --game-dir $installed`. Pass `--training` or `--lobby` to skip the main menu.

## Run the checks

Use the **.NET 10 SDK** for the simulation. The first two commands after setting `$tests` work without a game installation. The last one connects local clients over loopback.

```powershell
$tests = '.\game\Assets\Populous\Simulation\Tests~\SimulationChecks.csproj'
dotnet run --project $tests --configuration Release -- --offline
dotnet run --project $tests --configuration Release -- --shores
dotnet run --project $tests --configuration Release -- --shores loopback
```

For the original island scenarios, pass the path to World 1 in your updated installation. This also runs the LAN checks.

```powershell
$installed = 'C:\GOG Games\Populous 3'
dotnet run --project $tests --configuration Release -- "$installed\levels\levl2001.dat"
```

## Verify the download

Use the Python environment and paths from the build step above. Repeat `--installed` if you have additional installations to compare.

```powershell
& $python .\tools\test_release.py
& $python .\tools\art\check_people.py
& $python .\tools\art\check_shamans.py
& $python .\tools\release.py $player $zip --installed $installed --verify
```

The [packager](../tools/release.py) writes the ZIP and a SHA-256 checksum. It checks the [Windows file list](../tools/reference/windows-files.txt), compares packed files with the player, inspects Unity objects for audio and video, and checks the [reviewed project resources](../tools/reference/resources.sha256). With `--installed` it also looks for whole files copied from the game, including renamed copies.

Review new assets and their redistribution terms before changing the resource list. Keep the game, its installers, recordings and extracted data outside the project. The automated checks can catch accidental copies. They cannot establish who owns an asset.

Before sharing, extract the ZIP into an empty folder. Check the setup prompt with `--game-dir` pointing to an empty directory. Launch normally and check that the main menu opens before a map loads. Try **Play a skirmish**, both LAN forms, **Original maps → Inferno** and **Training**. Save a skirmish and an Inferno game, return to the main menu and resume both through **Load game**.

Keep Unity build logs, debug symbols and personal settings outside the download. Scan both the source history and the extracted Windows release for credentials. For example, run [Gitleaks](https://github.com/gitleaks/gitleaks) locally from the source root and use an extraction folder outside the repository.

```powershell
gitleaks git --redact=100 --log-opts=--all .
gitleaks dir --redact=100 $extracted
```

Set `$extracted` to the folder containing the launcher. Review any alerts before publishing. For bundled runtime files, compare the entire file against the matching Unity installation.

# ![Populous Remake](docs/images/archipelago.svg)

**Populous Remake** is an unofficial Windows patch for *Populous: The Beginning*. Raise a land bridge, sail a war party to a rival island, or play with up to seven friends on your local network.

<p align="center">
  <strong><a href="https://github.com/steenfatt/populousremake/releases/latest/download/PopulousRemake-Windows-x64.zip">Download the Windows patch ↓</a></strong>
  &nbsp; · &nbsp; <a href="https://github.com/steenfatt/populousremake/releases/latest">Release notes</a>
  &nbsp; · &nbsp; <a href="docs/guide.md">Player guide</a>
</p>

## Install on Windows 64-bit

Each player needs their own copy of the game. Follow these steps in order on **every PC**.

| Step | What to do |
| :--- | :--- |
| **1 · [GOG game](https://www.gog.com/en/game/populous_the_beginning)** | Install **Populous: The Beginning** through GOG Galaxy or the offline installer. Note the game folder. |
| **2 · [Enhanced Edition](https://www.populous3.info/)** | Under **Game update**, run PopRe’s **1.5 Windows installer** (tested with build **4752**). Choose **the same folder** as the GOG game. |
| **3 · [Remake patch](https://github.com/steenfatt/populousremake/releases/latest/download/PopulousRemake-Windows-x64.zip)** | Right-click the Windows ZIP, choose **Extract All** into **a separate folder**, then double-click **Play Populous Remake.cmd**. |

**First launch** · If you see *Find your installation*, click **Browse** and select `pop3_x64.exe` in the updated GOG folder. The patch remembers that location.

The patch runs from its own folder and reads the original maps, sprites, music and sound effects from your installation. Keep both folders. GitHub’s **Code → Download ZIP** contains source code. For the playable build, use **Download the Windows patch** above.

## Build on macOS (experimental)

You can build a native macOS player from source and import your own GOG game and Enhanced Edition data without running the Windows installers. See [macOS build and data setup](docs/macos.md). There is no prebuilt macOS release yet.

## Play your first game

**Play a skirmish → Start match** takes you straight into a small land battle on **Ridges** against one Easy opponent. To set up your own match, change the landscape, add opponents or pick teams before you start.

- **Play with friends** · Choose **Host a LAN game → Open room**. Friends on the same trusted network choose **Join a LAN game → Find rooms**.
- **Original maps** · Start with **Inferno**, a battle against three rival tribes. Choose **Standard** to build from scratch or **Established village** for a head start.
- **Training** · Learn to build a land bridge in **First crossing**, or try all 20 spells in **All spells**.

[Setup help](docs/guide.md#setup-help) · [Controls](docs/guide.md#controls) · [Multiplayer](docs/guide.md#play-with-friends) · [Build from source](docs/development.md)

---

An independent fan project, unaffiliated with Electronic Arts, GOG or the PopRe team. Thanks to [Populous: Reincarnated](https://www.populous3.info/) for maintaining the 1.5 update. [Game data and credits](docs/credits.md)

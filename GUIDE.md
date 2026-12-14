# Planetary Life Mod Manager — player guide

## What it is

A standalone mod manager for **Planetary Life**. It attaches the mod loader to your game itself:
the game code is not rewritten; only four small calls are added to `PlanetaryLife.dll` and
`PlanetaryLifeModLoader.dll` is placed next to it. Everything is reversible.

## Requirements

- Windows and the Steam version of Planetary Life.
- The downloaded archive `PlanetaryLifeModManager-win-x64.zip` (everything needed is inside; you do not need to install .NET).

## Step 1. Unpack the archive

Anywhere you like, for example `C:\Games\PlanetaryLifeModManager`.

Inside you will see `PlanetaryLifeModManager.exe`, `PlanetaryLifeModLoader.dll`, `Launch.bat` and other files.
Do not delete them or move them out one by one — keep the folder as a whole.

## Step 2. If you installed the old loader before

If you already installed a previous version (the one that replaced `PlanetaryLife.dll` entirely), do this:

1. Steam → right-click **Planetary Life** → **Properties** → **Installed Files** →
   **Verify integrity of game files** — Steam restores the original DLL.
2. Delete `PlanetaryLife.dll.orig`, `PlanetaryLife.deps.json.orig` and `PlanetaryLifeModLoader.dll`
   from `...\Planetary Life\data_PlanetaryLife_windows_x86_64\` if they are there.

The launcher will warn you if it finds the old loader.

## Step 3. Start the game

Double-click **`Launch.bat`**.

It opens a console window and does two things:
1. Applies the patch to the game (shows `ok: Patched ...`).
2. Starts the game.

If Windows SmartScreen warns you: **More info → Run anyway**.

You can also do it manually from a console in the manager folder:
```
PlanetaryLifeModManager.exe patch
PlanetaryLifeModManager.exe launch
```

## Step 4. Mods

- Put mod folders into `%APPDATA%\Godot\app_userdata\Planetary Life\mods\`
  (or into the `mods` folder next to `PlanetaryLife.exe`).
- List installed mods: `PlanetaryLifeModManager.exe mods`.
- The game's main menu has a **Mods** button.
- The mod shop is fixed to `Dimon3000-y/planetary-life-mods` (built into the loader): open **Mods → Mod shop**,
  press **Install** on a mod — it downloads and is hot-loaded immediately, no restart needed.
- Hot reload: drop a mod folder while the game is running and it is picked up within a couple of seconds.

## Disable / roll back

- Start the game without mods: `--no-mods` launch option in Steam.
- Remove the patch completely and restore the original game:
  ```
  PlanetaryLifeModManager.exe unpatch
  ```
- If Steam updated the game and restored its own DLL: delete `PlanetaryLife.dll.orig` and
  `PlanetaryLife.deps.json.orig` and run `Launch.bat` again.

## Security

Mods with a `.dll` run code with the game's permissions. Only install mods you trust.

## Useful commands

```
PlanetaryLifeModManager.exe status                     — status
PlanetaryLifeModManager.exe mods                       — list mods
PlanetaryLifeModManager.exe mods enable <id>           — enable a mod
PlanetaryLifeModManager.exe mods disable <id>          — disable a mod
PlanetaryLifeModManager.exe store list <owner/repo>    — list mod releases from GitHub
PlanetaryLifeModManager.exe store install <owner/repo> <tag> — install a mod from a release
```

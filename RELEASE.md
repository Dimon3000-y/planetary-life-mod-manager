# GitHub releases — what to upload and where

The ready-to-upload archives are in the `Релизы\` folder:

| File | Purpose | Recommended repository / tag |
|---|---|---|
| `PlanetaryLifeModManager-win-x64.zip` | the mod loader itself (self-contained, 36 MB) | loader repository, tag `v1.1.4` |
| `PlanetaryLifeModManager-source.zip` | source code of the loader and manager | loader repository (source) |
| `time_speed_x50_x100.zip` | "Time speed x50/x100" mod | mods repository, tag `time_speed_x50_x100-v1.0.0` |
| `civilizations_unlocked.zip` | "Civilizations Unlocked" mod | mods repository, tag `civilizations_unlocked-v1.1.0` |

Every mod zip contains one mod folder with `mod.json` at its root — the format the mod shop understands.

## Publishing without git (in the browser)

1. Sign up at github.com and confirm your email.
2. Create a **public** repository for the loader, for example `planetary-life-mod-manager`.
   - Open the **Releases** tab → **Draft a new release**.
    - Tag: `v1.1.4`, Title: `Planetary Life Mod Manager v1.1.4`.
   - Paste the text of `GUIDE.md` (or short: unpack, run `Launch.bat`) into the description.
   - **Attach binaries**: drag in `PlanetaryLifeModManager-win-x64.zip`.
   - **Publish release**.
   - Share the release link with players.
3. Create another **public** repository for mods, for example `planetary-life-mods`.
   - One release per mod:
     - Tag: `time_speed_x50_x100-v1.0.0`, attach `time_speed_x50_x100.zip`;
     - Tag: `civilizations_unlocked-v1.1.0`, attach `civilizations_unlocked.zip`.
   - In game: **Mods → Mod shop → username/planetary-life-mods → Save** — cards with an Install button appear.

## What NOT to upload

- `Игра\Planetary Life\` — decompiled game code.
- The old `Мод лоадер\` folder (it contains `prebuilt/PlanetaryLife.dll` and a patch with game code).
- Intermediate `bin\`, `obj\`, `.godot\` — not needed.

## Tips

- Do not put the loader zip into the mods repository: the shop would list it as a mod and installing it would not work.
- For the loader source, you can create a separate repository and upload the project files
  (`PlanetaryLifeModLoader\`, `PlanetaryLifeModManager\`, `README.md`, `GUIDE.md`, `THIRD-PARTY-NOTICES.txt`, `build.cmd`).
- Good to mention in the release description: "unsigned exe, SmartScreen may warn — More info → Run anyway".

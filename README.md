# Planetary Life Mod Manager

Standalone mod loader for **Planetary Life** — no longer baked into the game, and **it does not ship any game code**.
Everything works through two files:

- `PlanetaryLifeModManager.exe` — the manager (patching, launching, mod shop, mod list).
- `PlanetaryLifeModLoader.dll` — the loader itself and the mod API (`PlanetaryLife.Modding.Mod`).

## How it works

`patch` does three things, all reversible with `unpatch`:

1. Copies your `PlanetaryLife.dll` to `PlanetaryLife.dll.orig` (backup, done once).
2. Adds exactly four `call` instructions to it, pointing at `PlanetaryLifeModLoader.dll` (via Mono.Cecil),
   at the entry points: `Universe._Ready`, `MainMenu._Ready`, `MainMenu.StartMenu`, `MainGame.StartGame`.
3. Places `PlanetaryLifeModLoader.dll` next to the game and appends one entry to `PlanetaryLife.deps.json`,
   so the game resolves the loader in its own `AssemblyLoadContext`.

The game is not rebuilt and no game code is shipped — just four call instructions on top of your own DLL.

## Install (once)

> If the old loader was installed before (the one that replaced `PlanetaryLife.dll` entirely), first
> restore the original game files: Steam → right-click **Planetary Life** → **Properties** →
> **Installed Files** → **Verify integrity of game files**. Then delete `PlanetaryLife.dll.orig`,
> `PlanetaryLife.deps.json.orig` and `PlanetaryLifeModLoader.dll` from
> `...\Planetary Life\data_PlanetaryLife_windows_x86_64\` if they are still there.

1. Put the `dist\` folder anywhere you like (it contains `PlanetaryLifeModManager.exe`, `PlanetaryLifeModLoader.dll`, `Mono.Cecil.dll`, etc.).
2. In a console:
   ```
   PlanetaryLifeModManager.exe patch
   PlanetaryLifeModManager.exe launch
   ```
3. The game starts with mods. Put mods into `%APPDATA%\Godot\app_userdata\Planetary Life\mods\`
   (or into the `mods` folder next to `PlanetaryLife.exe`).

## Commands

```
PlanetaryLifeModManager.exe status                     — game and patch status
PlanetaryLifeModManager.exe patch                      — apply the reversible patch
PlanetaryLifeModManager.exe unpatch                    — restore the original DLL
PlanetaryLifeModManager.exe launch                     — patch if needed and start the game
PlanetaryLifeModManager.exe mods                       — list installed mods
PlanetaryLifeModManager.exe mods enable|disable <id>   — enable/disable a mod
PlanetaryLifeModManager.exe store list [owner/repo]    — GitHub releases with a .zip asset (default repo if omitted)
PlanetaryLifeModManager.exe store install [owner/repo] <tag>
```

`--game-dir PATH` overrides the game folder (defaults to the Steam install path).

## Mods in game

The **Mods** button in the main menu, hot reload (drop a folder and it is picked up within a couple of seconds),
and the **Mod shop** tab for GitHub releases all live in `PlanetaryLifeModLoader.dll` and work as before.
Disabling an already loaded DLL mod still requires a restart (its assembly cannot be unloaded).

The mod shop is bound to the repository `Dimon3000-y/planetary-life-mods`, fixed in the loader source: open
**Mods → Mod shop** and press **Install** on a mod — it is downloaded and hot-loaded immediately. It cannot be
changed from the game or the config.

## Built-in tutorials (Mods → Tutorials)

The **Mods** menu has a **Tutorials** button with short, practical lessons for beginners. The focus is small
mods, not remaking the whole game: a new body part, a new fruit/nut, a new cell organelle and a city rule are
shown as JSON-only mods that need no compiler. A short C# lesson shows how to add code only when JSON is not
enough, and a publishing lesson explains localization and GitHub releases.

Each JSON lesson has a **Copy code** button and a **Create starter mod** button. The starter is written into
`user://mods/tutorial_*` with `mod.json`, `content/...` and `translations/strings.json` already set up; edit
the JSON and restart the game to see it. The lesson screen can also open the mods folder directly. This makes
a first playable mod possible without setting up a C# project.

## In-game Modding studio (Моды → Мастерская модов)

The workbench is an actual editor inside the game, not just documentation:

- **Create a mod** — enter id, name and description, choose a type (new body part, fruit/nut, cell organelle
  or city rule) and press **Create**. A ready JSON-only mod is written to `user://mods/<id>`.
- **Edit files in-game** — pick any of your mods, choose a file (`mod.json`, `content/...`,
  `translations/...`, README) and edit it in the built-in text editor. JSON is validated before saving.
- **Apply changes** — the Save button writes the file and rescans mods; the built-in **Restart game** button
  actually reloads the game with the edited content.
- **Open the folder** — for models, textures, DLLs and C# projects that cannot be edited as plain text.

The studio deliberately focuses on tiny mods: one component or one rule at a time, as described in the
tutorials. C# mechanics still use a normal external .NET project (see the C# lesson); the studio can edit the
resulting `.cs`/`.csproj` files too, but does not compile them.

## For mod authors

A mod now references the **separate loader assembly**, not the game. The `Mod` base class lives in
`PlanetaryLifeModLoader.dll`. If your project references both `PlanetaryLife.dll` and
`PlanetaryLifeModLoader.dll`, give the loader an alias to avoid a name conflict on `PlanetaryLife.Modding`:

```xml
<Reference Include="PlanetaryLifeModLoader">
  <HintPath>...\PlanetaryLifeModLoader.dll</HintPath>
  <Aliases>loader</Aliases>
  <Private>false</Private>
</Reference>
```

```csharp
extern alias loader;

public class MyMod : loader::PlanetaryLife.Modding.Mod
{
    public override void OnLoad() { Context.LogInfo("hello"); }
}
```

The rest of the API (`Context`, `ModLoader`, `OnResourcesLoaded`, JSON/`.tres` content, translations, packs)
is unchanged.

### Localized mod names and descriptions

In `mod.json`, `name` and `description` can be either a string or an object with language codes:

```json
{
  "name": { "en": "Giant Worlds", "ru": "Гигантские миры" },
  "description": { "en": "Adds planets...", "ru": "Добавляет планеты..." }
}
```

The mod list and details panel pick the current game language, then fall back to `en`, then to the first available
translation. The old string form keeps working. The language keys use the same two-letter codes as the game:
`en`, `es`, `fr`, `de`, `it`, `zh`, `pt`, `ru`, `ja`.

## Building from source

Requires the .NET 10 SDK. From the project folder:

```
build.cmd
```

It builds `PlanetaryLifeModLoader` and `PlanetaryLifeModManager` and puts the ready-to-run folder in `dist\`.

## Security

Mods with a `.dll` run code with the game's permissions. Only install mods you trust.

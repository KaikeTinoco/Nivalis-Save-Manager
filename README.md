# Nivalis Save Manager

A profile-based save manager, campaign branch/fork tool, additive multi-profile sync engine, and event-driven autosave router for **Nivalis Nights** (**BepInEx 6 IL2CPP / .NET 6**).

---

## Features

- **Isolated Campaign Profiles:** Organizes `.sav` + `.png` saves into dedicated profile folders while preserving global game files (`global.sav`, `graphicsSettings.cfg`, logs, and other mod folders).
- **Forking from Any Point:**
  - Create a blank profile for a clean New Game.
  - Fork any existing save from any profile (preserving `ForkOrigin` metadata and optional `NivalisCharacterProfile` sidecar JSONs).
  - **Fork from current live gameplay moment** directly from the in-game panel (`F8`), optionally switching into the new branch without reloading the scene.
- **Separate or Simultaneous (Additive) Updates:**
  - Play strictly in one active profile, or enable **Sync** on multiple profiles to replicate new saves additively based on `SyncScope` (`ManualOnly`, `AutoSaveOnly`, `Both`).
  - Replicating saves never deletes or overwrites history in target profiles (collision-safe naming `sync_<sourceSlug>_<saveName>`).
  - Deleting a save only removes it from that profile — never from sync peers.
  - Manual **Enviar para...** action to copy any individual save to one or all profiles.
- **Optional `Nivalis Auto Save` Integration (Soft Dependency):**
  - Automatically detects `pineapple54.nivalisautosave` and reads its public config file (`pineapple54.nivalisautosave.cfg`) without touching obfuscated plugin code.
  - Routes `autosave_*` (from `Nivalis Auto Save`) and `AUTOSAVE_*` (native game autosaves) to your chosen target profile (`Follow Active` or fixed profile) and optional custom storage directory.
  - Uses staging name rewriting (`__nsm_routed_*`) when routing cross-profile so `autosave_1` never overwrites the active profile's `autosave_1`.
  - Per-profile autosave slot rotation (`MaxAutoSaveSlotsPerProfile`) that never prunes manual saves.
- **4 Configurable Event Autosave Triggers (Works Standalone Too):**
  1. **Quest Completed** (default: ON, `30s` cooldown)
  2. **Dialogue Completed** (default: ON, `45s` cooldown, optional minimum duration filter)
  3. **Venue Working Hours Ended** (default: ON, `60s` cooldown, **Ramen Noir** pre-selected, supports multi-select or *All player venues*)
  4. **Region Changed** (default: ON, `20s` cooldown, timing mode `Auto` / `BeforeTravel` / `AfterArrival` / `Both`; `Auto` picks `AfterArrival` when `NivalisAutoSave.SaveBeforeTravel` is ON)
  - All triggers pass through a global anti-duplicate cooldown (`15s` default) and a safe deferred queue (`30s` timeout) that waits for `PreventSaving`, pause locks, and travel states to clear.
- **Optional Steam Cloud Compatibility (Safe for Offline / Non-Steam Installs):**
  - **Zero Steamworks API calls** and no hardcoded Steam paths at runtime.
  - `SteamCloudCompatibleMirror = false` (**default — Offline / Isolated**): stores the profile repository and backups outside the game's save folder at `<BepInExRoot>/NivalisSaveManagerData/` (or `CustomRepositoryPath`).
  - `SteamCloudCompatibleMirror = true` (**optional — Steam Cloud Mirror**): stores the repository at `<persistentDataPath>/NivalisSaveManager/` so Steam Cloud can sync it along with your active profile.
- **In-Game Dark UI (`F8`) & Native Menu Integration:**
  - 3 tabs (`Perfis & Saves`, `Auto Save & Roteamento`, `Triggers`), 7 dark themes, PNG save thumbnails, cached `SaveHeader` metadata (day/time, money, quests), draggable header, `InputSystem` mouse-wheel scrolling, and optional toast notifications.
  - Injects a **Save Profiles** button into the Title and Pause menus (`MainMenuUI`).
  - Injects a compact **Active Profile** switcher bar into the native `SaveUI` and `LoadUI`.
- **Safety First:**
  - First-run migration creates a permanent backup (`_backups/pre-migration-<ts>/`) before importing existing saves into `Default`.
  - Rolling pre-switch backups (default: last 5 switches) and atomic `.nsm.tmp -> rename` writes on every file copy/metadata update.

---

## Requirements

- **Nivalis Nights**
- **BepInEx 6 (Unity IL2CPP x64)** — tested against `6.0.0-be.788` (Unity `2020.3.49f1`, `.NET 6`)
- *(Optional)* **Nivalis Auto Save** (`pineapple54.nivalisautosave`)
- *(Optional)* **NivalisCharacterProfile** (sidecar slot JSONs are preserved per profile automatically)

---

## Installation

### Windows
1. Install **BepInEx 6 IL2CPP** into your `Nivalis Nights` folder.
2. Copy `NivalisSaveManager.Plugin.dll` and `NivalisSaveManager.Core.dll` into:
   ```text
   Nivalis Nights\BepInEx\plugins\NivalisSaveManager\
   ```
3. Launch the game once to generate `BepInEx\config\com.kaikdev.nivalis.savemanager.cfg`.

### Linux / Steam Deck (Proton)
1. Ensure Steam launch options include:
   ```text
   WINEDLLOVERRIDES="winhttp=n,b" %command%
   ```
2. Copy both DLLs into:
   ```text
   ~/.local/share/Steam/steamapps/common/Nivalis Nights/BepInEx/plugins/NivalisSaveManager/
   ```

---

## Hotkeys

| Key | Action |
|---|---|
| `F8` *(configurable `F1`–`F12`)* | Toggle Save Manager panel |
| `Esc` | Close active modal or panel |
| Mouse wheel | Scroll hovered list/tab |

---

## Configuration (`BepInEx/config/com.kaikdev.nivalis.savemanager.cfg`)

| Section | Key | Default | Description |
|---|---|---|---|
| `General` | `ToggleKey` | `F8` | Panel hotkey (`F1`–`F12`) |
| `General` | `PauseWhileOpen` | `false` | Pause game time while panel is open |
| `General` | `ShowToastNotifications` | `true` | Show top-right toast notifications |
| `General` | `InjectMenuButtons` | `true` | Add `Save Profiles` button to Title & Pause menus |
| `General` | `InjectSaveLoadProfileBar` | `true` | Add quick profile switcher bar to `SaveUI` / `LoadUI` |
| `General` | `Theme` | `Obsidian` | Dark theme (`Obsidian`, `Amber`, `Cyan`, `Emerald`, `Crimson`, `Violet`, `Mono`) |
| `Storage` | `SteamCloudCompatibleMirror` | `false` | `false` = Offline/Isolated in `BepInEx/NivalisSaveManagerData`; `true` = mirror repo inside `<persistentDataPath>/NivalisSaveManager` for Steam Cloud |
| `Storage` | `CustomRepositoryPath` | `""` | Override base directory for all profiles and backups |
| `Storage` | `AutoSaveCustomDirectory` | `""` | Optional custom directory for autosaves |
| `Storage` | `MirrorAutoSavesToGameRoot` | `false` | Mirror custom-folder autosaves to game root so they show in native `LoadUI` |
| `Storage` | `MaxAutoSaveSlotsPerProfile` | `5` | Max autosaves retained per profile (`1`–`20`) |
| `Storage` | `MaxPreSwitchBackups` | `5` | Rolling backups kept before profile switches (`1`–`15`) |
| `Storage` | `InterceptNativeAutoSaves` | `true` | Route native `AUTOSAVE_*` files through the autosave router |
| `Triggers` | `QuestCompletedEnabled` / `QuestCooldownSeconds` | `true` / `30` | Autosave on quest completion |
| `Triggers` | `DialogueCompletedEnabled` / `DialogueCooldownSeconds` | `true` / `45` | Autosave when a conversation ends |
| `Triggers` | `MinDialogueDurationSeconds` | `0` | Ignore dialogues shorter than this duration |
| `Triggers` | `VenueCloseEnabled` / `VenueCloseCooldownSeconds` | `true` / `60` | Autosave when selected venue(s) close |
| `Triggers` | `WatchAllPlayerVenues` | `false` | Watch all player-owned venues instead of CSV list |
| `Triggers` | `WatchedVenuesCsv` | `Ramen Noir` | Comma-separated watched venue names/IDs |
| `Triggers` | `RegionChangedEnabled` / `RegionCooldownSeconds` | `true` / `20` | Autosave on region change |
| `Triggers` | `RegionTriggerMode` | `Auto` | `Auto`, `BeforeTravel`, `AfterArrival`, or `Both` |
| `Triggers` | `GlobalAutoSaveCooldownSeconds` | `15` | Anti-duplicate cooldown across all autosave sources |
| `Triggers` | `PendingQueueExpirationSeconds` | `30` | Drop queued triggers if save locks stay active too long |

---

## Building & Testing

```bash
dotnet test NivalisSaveManager.sln -c Release
dotnet build NivalisSaveManager.sln -c Release -p:DeployToGame=true
```

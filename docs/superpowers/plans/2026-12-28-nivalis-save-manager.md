# Nivalis Save Manager — Implementation Plan

**Goal:** Build Nivalis Save Manager (BepInEx 6 IL2CPP / `.NET 6`) with isolated profile branches, forking, additive simultaneous sync, optional `Nivalis Auto Save` integration with configurable storage path and target profile, 4 configurable game-event autosave triggers, and optional Steam Cloud mirror compatibility (default `false`, zero Steamworks API usage).

**Spec:** `docs/superpowers/specs/2026-12-28-nivalis-save-manager-design.md`

## Tasks
- [x] Task 1: Repository initialization, docs, and solution scaffolding
- [ ] Task 2: Core models, `AtomicFileOps`, `ManifestStore`, `SidecarSync`, and `ProfileRepository` (TDD)
- [ ] Task 3: `AtomicDeltaSyncEngine` with rolling backups and non-save protection (TDD)
- [ ] Task 4: `AutoSaveClassifier`, `SlotRotator`, `AutoSaveRouter`, and `SimultaneousSyncCoordinator` (TDD)
- [ ] Task 5: `TriggerPolicy`, cooldown tracker, and deferred 30s save queue (TDD)
- [ ] Task 6: Plugin config, `NivalisAutoSaveBridge`, `SaveHeaderReader`, `SaveManagerRuntime`, `TriggerCoordinator`, `SaveManagerDriver`, `Plugin.cs`
- [ ] Task 7: Harmony patches for serialization and the 4 autosave triggers
- [ ] Task 8: Native UI integration (`MainMenuUI`, `SaveUI`, `LoadUI`) and dark in-game panel (`F8`)
- [ ] Task 9: README, full test verification, Release build + deploy check

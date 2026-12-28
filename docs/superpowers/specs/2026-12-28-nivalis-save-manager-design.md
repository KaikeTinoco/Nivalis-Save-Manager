# Nivalis Save Manager — Design Document

> **Data:** 2026-12-28
> **Target:** Nivalis Nights — BepInEx 6 Unity IL2CPP (`.NET 6`, Unity `2020.3.49f1`)
> **Repository:** `https://github.com/KaikeTinoco/Nivalis-Save-Manager.git`

## 1. Intenção, Goals e Anti-Goals

O **Nivalis Nights** grava todos os saves (`.sav` + `.png`) misturados na raiz `Application.persistentDataPath`, sem perfis, sem ramificação (forks) e sem triggers contextuais de autosave. O **Nivalis Save Manager** organiza campanhas em perfis isolados, permite criar forks de qualquer ponto, sincronizar múltiplos perfis simultaneamente de forma aditiva, rotear autosaves do **Nivalis Auto Save** (e nativos) para o perfil/pasta configurados e disparar autosaves em 4 eventos do jogo.

### Goals
- Perfis isolados em pastas reais com criação limpa, fork de save existente ou fork do momento atual.
- Atualização separada (perfil ativo) ou simultânea (replicação aditiva para um grupo de perfis marcados + envio sob demanda).
- Painel próprio in-game (`F8` + botão no `MainMenuUI`, dark translucent UI no padrão do `NivalisAnalyst`) + barra/troca rápida de perfil na `SaveUI`/`LoadUI` nativa.
- Integração opcional (soft dependency) com `Nivalis Auto Save` (`pineapple54.nivalisautosave`), roteando `autosave_*` e `AUTOSAVE_*` para perfil e pasta configuráveis com rotação independente por perfil.
- 4 triggers configuráveis (Completar Quest, Completar Conversa, Fim do horário de funcionamento de Venue com Ramen Noir padrão, Mudança de Região) funcionando mesmo sem `Nivalis Auto Save`.
- **Sincronização com Steam Cloud opcional** (`SteamCloudCompatibleMirror`, padrão `false`):
  - **Modo Offline / Isolado (padrão `false`):** repositório e backups ficam fora de `persistentDataPath` (em `<BepInExRoot>/NivalisSaveManagerData/` ou pasta customizada), sem APIs do Steamworks e sem exigir Steam Cloud — seguro para qualquer versão do jogo (inclusive offline/non-Steam).
  - **Modo Steam Cloud Compatível (`true`):** repositório padrão em `<persistentDataPath>/NivalisSaveManager/` e espelhamento dos saves/autosaves ativos na raiz do jogo.
- Compatibilidade total com jogo vanilla e sidecars do `NivalisCharacterProfile`.

### Non-Goals
- Editor interno de `.sav`, sincronização em nuvem própria, app desktop separado, ou reimplementar o timer por minuto do `Nivalis Auto Save`.

### Anti-Goals
- Nunca apagar/corromper saves (sempre backup prévio + escrita atômica `.nsm.tmp -> rename`).
- Nunca usar reflection/patches em métodos ofuscados do `NivalisAutoSave.dll`.
- Nunca usar APIs Steamworks ou paths Steam hardcoded em runtime.
- Nunca chamar `SerializationManager.Save` enquanto `PlayerInputManager.PreventSaving`, `IsOpeningPauseMenuDisabled` ou `TravelManager.IsPlayerTravelling` estiverem ativos.
- Nunca mover/apagar `global.sav`, `graphicsSettings.cfg`, logs ou pastas de outros mods.

## 2. Arquitetura (2 Camadas)

- **`NivalisSaveManager.Core`** (`net6.0`, puro C# / testado com xUnit): modelos, `AtomicFileOps`, `ManifestStore`, `SidecarSync`, `ProfileRepository`, `AtomicDeltaSyncEngine`, `AutoSaveClassifier`, `SlotRotator`, `AutoSaveRouter`, `SimultaneousSyncCoordinator`, `TriggerPolicy`.
- **`NivalisSaveManager.Plugin`** (`net6.0`, BepInEx 6 IL2CPP): config, `NivalisAutoSaveBridge`, `SaveHeaderReader`, `SaveManagerRuntime`, `TriggerCoordinator`, `SaveManagerDriver`, patches Harmony (`SerializationPatches`, `TriggerPatches`, `MainMenuPatch`, `SaveLoadUiPatch`) e UI dark (`F8`).
- **`NivalisSaveManager.Tests`** (`net8.0`, xUnit `2.9.2`): suíte unitária cobrindo toda a camada crítica de disco, perfis, sync e triggers.

## 3. Fluxos Críticos
1. **Primeira Execução:** backup completo em `_backups/pre-migration-<ts>/` (ignorando `global.sav`), cria perfil `Default`, importa cópias e mantém a raiz intacta.
2. **Fork:** a partir de save existente ou do momento atual (`save_fork_<yyyyMMdd_HHmmss>`), preservando `ForkOrigin` e sidecars `NivalisCharacterProfile`.
3. **Troca de Perfil:** limpa `*.nsm.tmp`, flush delta do perfil atual, rolling backup (máx 5 em `_backups/pre-switch-<ts>/`), remove só arquivos rastreados do perfil anterior, restaura delta do perfil alvo e sidecars. In-game oferece carregar o último save do destino ou continuar ali.
4. **Sync Simultâneo (Aditivo):** copia novos saves para `SyncGroupProfileIds` conforme `SyncScope` (`ManualOnly`/`AutoSaveOnly`/`Both`), sem nunca sobrescrever ou apagar histórico dos destinos.
5. **Roteamento Cross-Profile:** quando `AutoSaveTargetProfileId != ActiveProfileId` (ou pasta custom sem espelho), Prefix reescreve `saveName` para `__nsm_routed_<ts>` evitando colisão com `autosave_1` do perfil ativo.
6. **4 Triggers + Fila Segura:** `QuestCompleted` (`30s`), `DialogueCompleted` (`45s`, filtro de duração mínima), `VenueWorkingHoursEnded` (`60s`, transição `true -> false`, Ramen Noir padrão ou multi-select/"Todas"), `RegionChanged` (`20s`, modo `Auto`/`BeforeTravel`/`AfterArrival`/`Both`), com cooldown global anti-duplicidade (`15s`) e expiração da fila em `30s`.

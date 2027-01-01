# Phase C: 《算力群岛》日常同伴世界与《顺风的下午》Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use `superpowers:subagent-driven-development` (recommended) or `superpowers:executing-plans` to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Deliver the finalized Phase C playable companion-world experience (`C1a → C1b → C2 → C3`) on `MainIsland.unity`: independent AI-girl residents with non-teleporting possession switching, spontaneous reading peek-and-share interaction, Free Observe photography, 《鲸潮观测站 · 顺风的下午》3D anime vignette, symmetric 2D camp portraits, commemorative 2D CG, observatory journal, and honest cross-session memory—while preserving optional Compute Tide combat intact and M4 frozen.

**Architecture:** Incremental evolution (Approach A + Approach B's independent-entity/control-separation core). In `CampCasual` mode, each resident runs on its own `IslandCharacterActor` registered in `IslandResidentRegistry` (keyed by stable `CharacterId`, loaded once without destroy/rebuild on switch) and controlled via `DailyPossessionController` + `SimpleOrbitCameraRig.SetTargetSmooth`. Entering optional `TideActive` snapshots daily state and hands control to the existing combat `PlayerRoot`; returning restores the exact pre-Tide daily state. Pure C# story progression and `SaveData` `schema_version = 2` live inside `packages/com.contextisles.domain/Runtime/` (`noEngineReferences: true`).

**Tech Stack:** Unity `6000.7.1f1` (ARM64) · URP `17.7.0` · `UniVRM 0.131.5` · `lilToon 2.4.1` · `Cinemachine 6.7.0` · `Timeline 6.7.0` · `Input System` · `netstandard2.1` / C# 9.0 pure domain library · `.NET 11` NUnit tests · Unity Test Framework `1.9.0` (EditMode & PlayMode) · Blender `5.2.6` (MIT props).

**Spec:** [docs/superpowers/specs/2026-12-31-contextisles-companion-world-design.md](../specs/2026-12-31-contextisles-companion-world-design.md)

## Global Constraints

- Domain package `packages/com.contextisles.domain/Runtime/` must keep `"noEngineReferences": true`, zero `.csproj`/`bin`/`obj` inside the UPM package, and compile cleanly via `tests/DomainCompat/ContextIsles.Domain.csproj` (`netstandard2.1`, `LangVersion 9.0`, `TreatWarningsAsErrors=true`).
- C# runtime files stay focused and under `~300` lines; zero `GameObject.Find` or brittle hierarchy string lookups; decouple cross-module communication via serialized references, interfaces, or typed events.
- Global slow-motion (if any) routes exclusively through `TimeScaleManager` with floor `0.05f` (never `0f`).
- Asset isolation: `unity/Assets/AssetsRestricted/` (including `.meta`) and `assets_staging/` remain strictly gitignored; `Public` and `PublicMainIsland` builds must report `RestrictedAssets=0`, `VRM=0`, `Mixamo=0`.
- Independent licensing: 3D models, standalone 2D portraits, derivative CGs, animations, and audio are each verified independently and logged in `docs/ASSET_LEDGER.md` (with source, version, attribution, AI-gen record if applicable, modifications, and 3-column distribution conclusions); **zero personal local paths, usernames, or session IDs** anywhere in public code or docs.
- M4 combat expansion remains **indefinitely frozen**; `M310CaptureHarness.cs` stays frozen (do not expand); no live LLM, no complex agent BT, no full day-night schedule, no 3rd AI girl, no heavy dress-up/studio/housing systems, no duplicated daily `.unity` scene.
- Every playable sub-phase (`C1a`, `C1b`, `C2`, `C3`) delivers: (1) double-clickable macOS local build (`ContextIslesMainIslandDemo.app`), (2) brief changelog, (3) suggested playtest scenes & controls, (4) known issues & next steps. Engineering pass and owner aesthetic sign-off are tracked separately.

- **Review Focus:**
  1. **Reading-pose preservation on switching to Claude (`[2]`)**: Switching control to Claude while she is reading at the desk must keep her reading posture and handheld book intact until the player sends real active directional input (`Key.W`/stick), then release cleanly on the same frame with zero stuck limbs or snapped teleport. *(Pinned in Task 2 & Task 4)*
  2. **Stroll state preservation across leader swaps & Free Observe**: Swapping leaders (`1`/`2`) or entering/exiting Free Observe (`[V]`) during an active stroll must preserve `FollowingPartner`, invite choices, and visited landmarks without resetting actors to camp or teleporting. *(Pinned in Task 3, Task 4 & Task 6)*
  3. **Optional Tide handoff, input isolation & clean daily shell**: Daily mode must disable combat inputs (`LMB`/`E`/`Q`/`R`) without locking shared camera or dialogue; Blue Anchor (`[F]`) takes priority over a following partner; confirming settlement via `[F]` must not bleed through to re-launch Tide on the same frame; entering `TideActive` mid-stroll and exiting via abandon/defeat/victory restores exact daily positions, leader, facing, companionship, and camera while keeping `ComputeShard` inactive and suppressing auto combat-return banners in `CampCasual`. *(Pinned in Task 1 & Task 4)*
  4. **Cancel-safe story memory & honest per-outing desk photo**: Cancelling《顺风的下午》mid-way must never overwrite prior `StoryChoices`, `FirstCompletedUtc`, or `UnlockedCgIds` (while any photo snapped stays independently in the album); desk display binds to the specific `LastStoryPhotoId` of the latest completed outing (never global `AlbumPhotos.Count > 0`), showing commemorative CG or observation record when absent or missing on disk, and ordinary scenery photos never replace story memory. *(Pinned in Task 9, Task 11 & Task 15)*
  5. **Backward-compatible `v1 → v2` save migration, zero-combat persistence & zero-restricted Public builds**: Loading legacy `schema_version = 1` saves with zero combat runs preserves all prior progression and upgrades cleanly to `schema_version = 2` via `MainIslandSaveCoordinator` (preserving write-protection on `>2`, write-failure retry, and reload verification); `PublicMainIsland` must stay `RestrictedAssets=0` via an explicit `BuildPublicMainIslandStandalone` gate and diff privacy scan (never treating skipped Unity in `verify_all.sh` as pass). *(Pinned in Task 9, Task 13, Task 14 & Task 15)*

---

## Phase Overview (`C1a → C1b → C2 → C3`)

| Sub-phase | Deliverable Scope | Reused Modules | Asset Dependencies & Sourcing | Key Technical Risks & Mitigations | Engineering Gate | Human Aesthetic Focus |
| --- | --- | --- | --- | --- | --- | --- |
| **`C1a`** *(earliest playable)* | Clean daily shell, combat input isolation, Tide snapshot/restore (no same-frame `[F]` re-launch), dual independent resident entities (`DeepSeek` + `Claude`), smooth non-teleporting possession (reading-pose preserved until real `W`), `[F]` chat + `[G]` invite/dismiss & free-stroll following, full test/harness migration | `MainIsland.unity`, `ThirdPersonMover`, `CharacterAvatarSpawner`, `CharacterLocomotionAnimator`, `CharacterExpressionController`, `CampPartnerPerformanceDirector`, `SimpleOrbitCameraRig`, `MainIslandExpeditionController` | **Zero blocking new external art assets** — reuses existing `lilToon` VRMs, handheld book, Mixamo locomotion, and observatory geometry | Dual `CharacterController`, shared input ownership, duplicate `CampPartnerNpc` & camera snap → `SetCombatInputEnabled(false)` distinct from `SetInputPausedForUi`, remove duplicate NPC from scene, modal key consumption, migrate MainIsland tests & harness | Domain (`69/69`) + full EditMode/PlayMode (incl. real-MainIsland C1a integration) + explicit `PublicMainIsland` `RestrictedAssets=0` + local `C1a` app build + independent reviewer pass | **Earliest hands-on check**: Is simply strolling together comfortably fun? Does switching into reading Claude feel natural? |
| **`C1b`** *(model audit gate)* | Spontaneous ~20s reading peek-and-share interaction, Free Observe (`[V]`), lightweight photo capture (`[P]`/`[H]`/`[T]` Sunset preview) saving PNG to `Album/`, daily animations, DeepSeek hair/stance polish, real healing BGM + breeze/page-turn/shutter SFX | `IslandAtmosphereController`, `IslandAudioDirector`, `CampPartnerPerformanceDirector`, `CharacterExpressionController`, `LocalVrmLilToonMigrationTool` | Free/CC0 healing sky-island BGM & ambient SFX (wind/pages/birds/shutter); curated Mixamo/OSS daily idle/walk/wave/chat clips; fallback procedural audio kept for Public build | Claude V3 lacks finger/eye/hair-spring bones; PNG capture must strip UI cleanly without corrupting input state → capture via `ScreenCapture`/`RenderTexture` after single-frame UI hide; run C1b 6-point audit honestly | C1b PlayMode tests (peek loop, `[V]` preserve follow, `[P]` PNG created UI-free) + `ASSET_LEDGER.md` updated + local `C1b` app build | Do they feel alive with distinct personalities? **Mandatory 6-criteria model audit**: decide whether to upgrade Claude 3D before C2/C3 |
| **`C2`** | Pure C# `Companion/` domain layer + `SaveData` v2 migration, perspective-aware invite (`immediate` / `finish_page`), 3 optional landmark banters, Cloud-Sea Overlook 3D multi-camera vignette, whale cloud naming & optional photo pause | `SaveSystem.cs`, `DialogueSystem.cs`, `SimpleOrbitCameraRig.SetCinematicOverride`, `CharacterExpressionController`, `StylizedCloudBank.shader` | Small MIT Blender meshes (`WhaleCloud.fbx`, `OverlookWindChimeSeat.fbx`); zero paid packs required | Vignette cancellation leaving actors stuck in `VignetteDirected` or overwriting prior memory → `try/finally`-equivalent exit reset + commit memory only on explicit `Completed` event | `dotnet test` (domain v1→v2, cancel-safety, branching) + C2 PlayMode tests + `PublicMainIsland` zero-restricted + local `C2` app build | Are there genuinely memorable, screenshot-worthy moments in《顺风的下午》? |
| **`C3`** | Symmetric DeepSeek 2D camp bust import, 《顺风的下午》2D commemorative CG (rough-draft batch → owner pick → polish), `[J]` Observatory Journal (real 3D album + 2D CG + dual character profiles), honest desk photo/record prop & cross-session memory callbacks | `ICharacterPortraitProvider`, `LocalPortraitOverrideSetupTool`, `CampDialogueBustOverlay`, `ContextIslesBuildTool`, `M39StylizedAssetBinder` | Local DeepSeek `631×1120` RGBA PNG (imported via CLI/env/picker, no personal path); 2D CG drafts/polish (AI-assisted + owner approval, 3D overlook snapshot fallback first); MIT desk frame prop | Personal path leak; 2D CG license conflation with 3D model; missing photo fabricating memory → automated privacy grep + independent `ASSET_LEDGER.md` entry + explicit `AlbumPhotos.Count > 0` branch | Full milestone gate: `dotnet test` + EditMode + PlayMode + `Public`/`PublicMainIsland` zero-restricted + 60s 1080p Metal benchmark + local `C3` app build | On reopening the game, does the observatory truly feel like it remembers you and the afternoon together? |

---

## File Structure & Module Map

**Pure C# Domain (`packages/com.contextisles.domain/Runtime/`)**
- Create `Companion/CompanionMemoryState.cs` — `AlbumPhotoRecord`, `CompanionMemoryData`, `CompanionStoryKeys`
- Create `Companion/DailyVignetteModel.cs` — `VignetteSpeakerLine`, `VignetteChoice`, `VignetteNode`, `DailyVignetteDefinition`, `LandmarkBanterDefinition`
- Create `Companion/DailyVignetteRunner.cs` — pure state machine supporting `N` participants, choice branching, cancel-without-commit, completion snapshot
- Create `Companion/BreezeAfternoonCatalog.cs` — 《顺风的下午》script, dual-perspective invites, 3 landmark banters, cross-session callback selector
- Modify `Save/SaveSystem.cs` — `CurrentSchemaVersion = 2`, seamless `v1` load, `>2` write protection, `CompanionMemory` serialization & idempotent helpers
- Test: `tests/DomainTests/PhaseCCompanionDomainTests.cs`

**Unity Runtime (`unity/Assets/_Project/Runtime/`)**
- Create `Companion/IslandResidentRegistry.cs` — ordered `CharacterId`-keyed resident directory
- Create `Companion/IslandCharacterActor.cs` — single persistent resident entity (`CompanionBehaviorMode` enum, cached avatar, reading-pose latch)
- Create `Companion/CompanionActorBrain.cs` — `AutonomousCamp` idle/desk-reading & elastic slope-safe `FollowingPartner`
- Create `Companion/DailyPossessionController.cs` — non-teleporting possession transfer (`1`/`2`…), reading-pose preservation, Free Observe toggle (`[V]`)
- Create `Companion/DailyModeCoordinator.cs` — `CampCasual <-> TideActive` snapshot/restore + daily shard/banner suppression flags
- Create `Companion/CampReadingInteractionDirector.cs` — autonomous ~20s peek-shift-lean-smile-share choreography
- Create `Companion/LandmarkBanterTrigger.cs` — cooldown-gated optional scenic banter (zero forced stops/cameras)
- Create `Companion/VignetteDirector.cs` — multi-camera 3D anime staging for Cloud-Sea Overlook, whale cloud reveal, naming choice & photo pause
- Create `Photo/PhotoAlbumStorage.cs` — safe PNG writer/reader under `Application.persistentDataPath/Album/`
- Create `Photo/FreeObservePhotoController.cs` — bounded free camera (`WASD`/`Q`/`E`/scroll FOV), `[T]` mood preview, `[H]` UI hide, `[P]` clean UI-free snapshot
- Create `UI/DailyCompanionHudOverlay.cs` — minimal unobtrusive proximity prompt & `[H]`-toggleable daily/observe hint bar
- Create `UI/DailyVignetteSubtitleOverlay.cs` — lightweight anime bottom subtitle + choice cards (no blocking full-height bust during duo scenes)
- Create `UI/ObservatoryJournalOverlay.cs` — `[J]` journal with real 3D photo album, unlocked 2D commemorative CG & dual character profiles
- Modify `Camera/SimpleOrbitCameraRig.cs` — add `SetTargetSmooth(Transform target, float duration = 0.35f)`
- Modify `World/IslandAtmosphereController.cs` — add `PhotoMoodPreview` (`Default`, `SunnyAfternoon`, `Sunset`, `AuroraNight`)
- Modify `Audio/IslandAudioDirector.cs` — support optional serialized/local external healing BGM & ambient SFX clips (`wind`, `page_turn`, `shutter`) with existing procedural fallback
- Modify `World/MainIslandExpeditionController.cs` — delegate daily clean-mode visibility, shard pause, auto combat-return suppression, and `TideActive` snapshot/restore to `DailyModeCoordinator`
- Modify `UI/ExpeditionHudOverlay.cs` & `UI/CombatHudController.cs` — hide combat/crystal/objective/F8 chrome in `CampCasual` daily mode
- Modify `UI/CampDialogueBustOverlay.cs` — allow symmetric DeepSeek/Claude single-character camp bust rendering

**Editor & Packaging (`unity/Assets/_Project/Editor/` & `tools/`)**
- Create `M4CompanionSceneSetupTool.cs` — wires resident actors, overlook wind-chime seat, 3 landmark triggers, whale cloud, desk memory prop & journal overlay (called by `M2MainIslandSetupTool.BuildMainIslandScene`)
- Modify `M2MainIslandSetupTool.cs` — invoke `M4CompanionSceneSetupTool.AttachToScene` during scene build
- Modify `LocalPortraitOverrideSetupTool.cs` — generalize batch/interactive import by `CharacterId` (`claude` & `deepseek`, CLI/env/file picker, zero hardcoded personal paths) storing nested sets in `LocalPortraitOverrides.asset`
- Modify `ContextIslesBuildTool.cs` — stage optional local 2D CG/audio override resources only for `LocalDevMainIsland` and clean `_TempLocalBuild` in `finally`
- Create `tools/blender/generate_phase_c_props.py` — reproducible MIT meshes (`WhaleCloud.fbx`, `OverlookWindChimeSeat.fbx`, `DeskMemoryFrame.fbx`)

---

## Sub-Phase `C1a`: Earliest Playable Living Observatory (Tasks 1–4)

### Task 1: Shared Companion Types, Daily Clean-World Shell, Combat Input Isolation & `CampCasual <-> TideActive` Handoff

**Files:**
- Create: `unity/Assets/_Project/Runtime/Companion/CompanionTypes.cs` *(plus `.meta`)*
- Create: `unity/Assets/_Project/Runtime/Companion/DailyModeCoordinator.cs` *(plus `.meta`)*
- Modify: `unity/Assets/_Project/Runtime/Combat/CombatEncounterController.cs`
- Modify: `unity/Assets/_Project/Runtime/World/MainIslandWorldStatePresenter.cs`
- Modify: `unity/Assets/_Project/Runtime/World/MainIslandExpeditionController.cs`
- Modify: `unity/Assets/_Project/Runtime/UI/ExpeditionHudOverlay.cs`
- Modify: `unity/Assets/_Project/Runtime/UI/CombatHudController.cs`
- Test: `unity/Assets/_Project/Tests/PlayMode/PhaseCDailyModePlayModeTests.cs` *(plus `.meta`)*

**Interfaces:**
- Produces:
  ```csharp
  public enum CompanionBehaviorMode { PlayerControlled = 0, AutonomousCamp = 1, FollowingPartner = 2, VignetteDirected = 3 }
  public struct DailyResidentSnapshot { public string CharacterId; public Vector3 Position; public Quaternion Rotation; public CompanionBehaviorMode Mode; public bool WasFollowing; public bool WasHoldingReadingPose; }
  public sealed class DailyModeCoordinator : MonoBehaviour {
      public bool IsDailyMode { get; }
      public bool AreShardsActive { get; }
      public bool SuppressAutoCombatReturnBanner { get; }
      public void EnterDailyMode();
      public void PrepareTideTransition(out string activeCharacterId, out Vector3 activePosition, out Quaternion activeRotation);
      public void RestoreAfterTideReturn();
      public void MarkModalDismissedThisFrame(bool interactKeyCurrentlyHeld);
      public bool ConsumeWorldInteractAllowed(bool interactKeyCurrentlyPressed);
      public IReadOnlyList<DailyResidentSnapshot> CaptureSnapshot();
  }
  // On CombatEncounterController:
  public bool IsCombatInputEnabled { get; }
  public void SetCombatInputEnabled(bool enabled);
  ```

- [ ] **Step 1: Write failing PlayMode test in lightweight fixture (`PhaseCDailyModePlayModeTests.cs`)**
  Assert: `IsDailyMode == true`, `AreShardsActive == false`, `SuppressAutoCombatReturnBanner == true`; `SetCombatInputEnabled(false)` blocks combat input (`LMB`/`E`/`Q`/`R`) without locking `_cameraRig.IsUiPaused` or blocking dialogue; `ComputeShard` remains inactive & non-triggerable in `CampCasual` across reload and Tide return; modal confirmation via `[F]` consumes the press so same-frame world `[F]` cannot re-launch Tide; abandon path runs via public `TriggerInteractable(tideAnchor)` (never private `FinishExpedition`). *(Full dual-resident round-trip across abandon/defeat/victory is verified on rebuilt `MainIsland.unity` in Task 4.)*
- [ ] **Step 2: Run PlayMode test to verify it fails**
- [ ] **Step 3: Implement `CompanionTypes.cs`, `DailyModeCoordinator.cs`, `CombatEncounterController.SetCombatInputEnabled`, shard guards in `MainIslandWorldStatePresenter`, modal consumption & daily handoff in `MainIslandExpeditionController`, and daily chrome hiding in `ExpeditionHudOverlay` / `CombatHudController`**
  Suppress legacy camp welcome banner and auto `CampReturnVictory`/`Defeat`/`Abandoned` feedback when `SuppressAutoCombatReturnBanner == true`. Keep `CombatHudController` resolving active player/partner dynamically (never blind `FindAnyObjectByType<ThirdPersonMover>()`).
- [ ] **Step 4: Run `PhaseCDailyModePlayModeTests` to verify PASS**
- [ ] **Step 5: Commit Task 1 (including `Companion.meta` and all new `.meta` files)**

---

### Task 2: Independent Daily Resident Entities & Smooth Non-Teleporting Possession

**Files:**
- Create: `unity/Assets/_Project/Runtime/Companion/IslandResidentRegistry.cs`
- Create: `unity/Assets/_Project/Runtime/Companion/IslandCharacterActor.cs`
- Create: `unity/Assets/_Project/Runtime/Companion/DailyPossessionController.cs`
- Modify: `unity/Assets/_Project/Runtime/Camera/SimpleOrbitCameraRig.cs`
- Test: `unity/Assets/_Project/Tests/PlayMode/PhaseCPossessionPlayModeTests.cs`

**Interfaces:**
- Consumes: `CompanionBehaviorMode` (from Task 1 `CompanionTypes.cs`), `CharacterIds`, `CharacterBaseSO`, `CharacterAvatarSpawner`, `ThirdPersonMover`, `CharacterLocomotionAnimator`, `CharacterExpressionController`, `CampPartnerPerformanceDirector`, `SimpleOrbitCameraRig`.
- Produces:
  ```csharp
  public sealed class IslandResidentRegistry : MonoBehaviour {
      public IReadOnlyList<IslandCharacterActor> Residents { get; }
      public void Register(IslandCharacterActor actor);
      public IslandCharacterActor FindById(string characterId);
      public IslandCharacterActor GetAtSlot(int index);
      public IslandCharacterActor FindPartnerOf(string characterId);
  }
  public sealed class IslandCharacterActor : MonoBehaviour {
      public string CharacterId { get; }
      public CompanionBehaviorMode BehaviorMode { get; }
      public bool IsHoldingReadingPose { get; }
      public GameObject SpawnedAvatar { get; }
      public void SetBehaviorMode(CompanionBehaviorMode mode, bool preserveReadingPose = false);
      public void NotifyActivePlayerMovement(); // auxiliary helper; real input intercepted at order -50
  }
  public sealed class DailyPossessionController : MonoBehaviour {
      public string PossessedCharacterId { get; }
      public bool IsDailyActive { get; }
      public bool SwitchToCharacterId(string characterId, bool instantCamera = false);
      public bool SwitchToSlot(int slotIndex);
  }
  // Added on SimpleOrbitCameraRig:
  public void SetTargetSmooth(Transform target, float transitionSeconds = 0.35f);
  public void SetTargetImmediate(Transform target);
  ```

- [ ] **Step 1: Write failing PlayMode tests in lightweight fixture (`PhaseCPossessionPlayModeTests.cs`)**
  Using real `InputSystem` virtual `Keyboard` (`Key.Digit2`, `Key.W`): both `"deepseek"` and `"claude"` exist simultaneously; switching keeps both world positions unchanged (`delta < 0.05m`) and `SpawnedAvatar` instance IDs identical; switching to reading Claude keeps `IsHoldingReadingPose == true` and `HasBookProp == true` while standing still (`0.4s`); pressing real virtual `Key.W` releases reading pose at order `-50`, triggers natural book close (`HasBookProp == false` within `0.45s`), and moves Claude forward on that same input!

- [ ] **Step 2: Run PlayMode test to verify it fails**
  Expected: FAIL (missing `IslandResidentRegistry` / `DailyPossessionController` / `SetTargetSmooth`).

- [ ] **Step 3: Implement `IslandResidentRegistry`, `IslandCharacterActor`, `DailyPossessionController`, and `SimpleOrbitCameraRig.SetTargetSmooth`**
  - `SimpleOrbitCameraRig.SetTargetSmooth` interpolates the camera pivot position (`Vector3.SmoothDamp` / `Lerp` in `LateUpdate` using `unscaledDeltaTime`) without snapping.
  - `IslandCharacterActor` keeps `ThirdPersonMover` input gated to `BehaviorMode == PlayerControlled && !IsHoldingReadingPose` (on first active WASD input while holding reading pose, release reading pose first so book closes smoothly and movement begins immediately on the same frame).
  - Never hardcode resident count to `2` in `IslandResidentRegistry` or `DailyPossessionController` (route `1`/`2`/`3..9` to `GetAtSlot(slotIndex)`).

- [ ] **Step 4: Run `PhaseCPossessionPlayModeTests` to verify it passes**
  Expected: PASS.

- [ ] **Step 5: Commit Task 2**
  ```bash
  git add unity/Assets/_Project/Runtime/Companion/IslandResidentRegistry.cs unity/Assets/_Project/Runtime/Companion/IslandCharacterActor.cs unity/Assets/_Project/Runtime/Companion/DailyPossessionController.cs unity/Assets/_Project/Runtime/Camera/SimpleOrbitCameraRig.cs unity/Assets/_Project/Tests/PlayMode/PhaseCPossessionPlayModeTests.cs
  git commit -m "feat(c1a): add independent daily residents and non-teleporting possession"
  ```

---

### Task 3: Basic Partner Invite & Elastic Free-Stroll Following

**Files:**
- Create: `unity/Assets/_Project/Runtime/Companion/CompanionActorBrain.cs`
- Modify: `unity/Assets/_Project/Runtime/Companion/DailyPossessionController.cs`
- Modify: `unity/Assets/_Project/Runtime/Companion/IslandCharacterActor.cs`
- Create: `unity/Assets/_Project/Runtime/UI/DailyCompanionHudOverlay.cs`
- Test: `unity/Assets/_Project/Tests/PlayMode/PhaseCFollowingPlayModeTests.cs`

**Interfaces:**
- Consumes: `IslandResidentRegistry`, `IslandCharacterActor`, `DailyPossessionController`, `ThirdPersonMover`.
- Produces:
  ```csharp
  public sealed class CompanionActorBrain : MonoBehaviour {
      public IslandCharacterActor FollowTarget { get; }
      public void StartFollowing(IslandCharacterActor leader);
      public void StopFollowingAndReturnCamp();
      public bool IsStrollingTogether { get; }
  }
  // On DailyPossessionController:
  public bool IsCompanionStrollActive { get; }
  public string InvitePartner(string partnerId);
  public void DismissPartner(string partnerId);
  ```

- [ ] **Step 1: Write failing PlayMode test for Review Focus #2 (stroll & leader swap preservation)**
  In `PhaseCFollowingPlayModeTests.cs`, assert:
  - Inviting Claude while controlling DeepSeek sets `claude.BehaviorMode == FollowingPartner`, `IsCompanionStrollActive == true`.
  - Moving DeepSeek `8m` forward brings Claude smoothly within `1.6m–3.2m` side-rear distance without falling below ground or colliding inside leader.
  - Calling `SwitchToCharacterId(CharacterIds.Claude)` mid-stroll **preserves** `IsCompanionStrollActive == true`, sets `claude.BehaviorMode == PlayerControlled`, and flips `deepseek.BehaviorMode == FollowingPartner` following Claude—zero camp reset, zero teleport.
  - Calling `DismissPartner` returns partner cleanly to `AutonomousCamp`.

- [ ] **Step 2: Run PlayMode test to verify it fails**
  Expected: FAIL.

- [ ] **Step 3: Implement `CompanionActorBrain.cs` and `DailyCompanionHudOverlay.cs`**
  - Keep side-rear target offset (`~2.1m` behind-right), hysteresis stop band (`1.8m–2.8m`), slope-safe `CharacterController.Move` with downward stick (reusing grounded logic), natural look-back on idle stop, and occasional brief jog-ahead look-back when player pauses on flat ground.
  - Extreme safety recovery ONLY when partner drops below kill-plane (`y < -3.5m`) or is stuck `> 22m` away out of line-of-sight.
  - `DailyCompanionHudOverlay` renders minimal bottom-center `[F]` prompt when near partner / optional Tide anchor and a collapsible `[H]` daily hint strip (no crystal count, no objective banner, no combat bars).

- [ ] **Step 4: Run `PhaseCFollowingPlayModeTests` to verify it passes**
  Expected: PASS.

- [ ] **Step 5: Commit Task 3**
  ```bash
  git add unity/Assets/_Project/Runtime/Companion/CompanionActorBrain.cs unity/Assets/_Project/Runtime/Companion/DailyPossessionController.cs unity/Assets/_Project/Runtime/Companion/IslandCharacterActor.cs unity/Assets/_Project/Runtime/UI/DailyCompanionHudOverlay.cs unity/Assets/_Project/Tests/PlayMode/PhaseCFollowingPlayModeTests.cs
  git commit -m "feat(c1a): add elastic partner following, leader swap and clean daily HUD"
  ```

---

### Task 4: Scene Wiring, Existing Test/Harness Migration, `.meta` Completeness & `C1a` Earliest Playable Build

**Files:**
- Create: `unity/Assets/_Project/Editor/M4CompanionSceneSetupTool.cs` *(plus `.meta`)*
- Modify: `unity/Assets/_Project/Editor/M2MainIslandSetupTool.cs` (remove duplicate `CampPartnerNpc` GameObject; keep `CampPartnerNpc.cs` compiling for frozen `M310CaptureHarness.cs`; call `M4CompanionSceneSetupTool.AttachToScene`)
- Modify: `unity/Assets/_Project/Runtime/Diagnostics/MainIslandVerificationHarness.cs` (resolve `ActiveMover` in Camp, rebind `CombatMover` / `CombatSwitcher` when Tide starts)
- Modify: `unity/Assets/_Project/Tests/EditMode/M310bObservatoryEditModeTests.cs` (exempt `Resident_*` alongside `CampPartnerNpc`)
- Migrate MainIsland PlayMode suites (preserving all valid book-reading, `[F]` chat, cancel, movement, combat & save guarantees — zero deleted/skipped tests): `M2MainIslandPlayModeTests.cs`, `M310bMovementPlayModeTests.cs`, `M310cCharacterPerformancePlayModeTests.cs`, `M310dPortraitAndAudioPlayModeTests.cs`, `M35IslandPolishPlayModeTests.cs`, `M37PolishPlayModeTests.cs`, `M38CombatAndLabPlayModeTests.cs`, `M310CombatConnectionPlayModeTests.cs`
- Create: `unity/Assets/_Project/Tests/EditMode/PhaseCSceneEditModeTests.cs` *(plus `.meta`)*
- Create: `unity/Assets/_Project/Tests/PlayMode/PhaseCMainIslandC1aIntegrationPlayModeTests.cs` *(plus `.meta`)*

**Interaction Disambiguation Rule (`C1a`):**
- Within `TideAnchor` radius (`3.8m`), `[F]` ALWAYS prioritizes `TideAnchor` (`"[F] 开启算力潮汐冒险（可选）"`) so a following companion never blocks Tide launch.
- Outside `TideAnchor` radius near a non-possessed partner, `[F]` opens Camp chat (preserving M3.10d.1 bust & `Cue_CampChat`) and `[G]` (or clickable button during chat) toggles **Invite to Stroll / Dismiss to Rest**.

- [ ] **Step 1: Write failing EditMode test (`PhaseCSceneEditModeTests.cs`) & full MainIsland integration test (`PhaseCMainIslandC1aIntegrationPlayModeTests.cs`)**
  Cover all 4 rows of Codex's C1a matrix with real virtual keyboard keys: enter & reading-Claude first-`W` release; chat + stroll + ramp + leader swap + dismiss + quiet `E`/`Q`/`LMB`; Blue Anchor `[F]` priority + round-trip via **abandon (anchor `Key.F`)**, **defeat (hazard)**, and **victory (Boss defeated)** confirmed via `Key.F` (zero second launch, zero accidental chat, zero auto combat-return banner, exact restoration of leader/positions/facing/follow/camera) + `Key.Enter` return; shards silent in daily mode.
- [ ] **Step 2: Implement `M4CompanionSceneSetupTool.cs`, rebuild `MainIsland.unity`, update `MainIslandVerificationHarness.cs` and migrate existing MainIsland tests**
- [ ] **Step 3: Do NOT delete any historical `.rgba` files in `assets_staging/`** *(cleanup deferred to a separate user-confirmed list).*
- [ ] **Step 4: Run full verification gates & explicit standalone builds**
  - `dotnet build tests/DomainCompat/ContextIsles.Domain.csproj -c Release && dotnet test tests/DomainTests/DomainTests.csproj -c Release`
  - Full Unity EditMode & PlayMode headless runs (independent XMLs, `total > 0 && failed == 0`)
  - Explicit `ContextIsles.Editor.ContextIslesBuildTool.BuildPublicMainIslandStandalone` (`RestrictedAssets=0, VRM=0, Mixamo=0`)
  - Explicit `ContextIsles.Editor.ContextIslesBuildTool.BuildLocalDevMainIslandStandalone` → `assets_staging/Builds/LocalDevMainIsland/ContextIslesMainIslandDemo.app`
  - Privacy scan across diff + verify every new `.cs` and folder `.meta` is tracked (clean-clone reproducible)
- [ ] **Step 5: Commit Task 4 (all scripts, `.meta`, folder `.meta`, `MainIsland.unity`, tests) locally & hand off to independent whole-C1a reviewer before delivering `C1a` bundle**

---

## Sub-Phase `C1b`: Spontaneous Reading Interaction, Free Observe, Photo & Model Audit (Tasks 5–8)

### Task 5: Autonomous ~20s Camp Reading Peek-and-Share Interaction

**Files:**
- Create: `unity/Assets/_Project/Runtime/Companion/CampReadingInteractionDirector.cs`
- Modify: `unity/Assets/_Project/Runtime/Companion/IslandCharacterActor.cs`
- Modify: `unity/Assets/_Project/Editor/M4CompanionSceneSetupTool.cs`
- Test: `unity/Assets/_Project/Tests/PlayMode/PhaseCReadingInteractionPlayModeTests.cs`

**Interfaces:**
- Produces:
  ```csharp
  public enum ReadingBeat { IdleSeparate = 0, PeekIn = 1, ShiftAway = 2, LeanCloser = 3, SmileAndShare = 4, SettleBack = 5 }
  public sealed class CampReadingInteractionDirector : MonoBehaviour {
      public ReadingBeat CurrentBeat { get; }
      public bool IsPlaying { get; }
      public void ForceTriggerForTest();
      public void CancelCleanly();
  }
  ```

- [ ] **Step 1: Write failing PlayMode test**
  Must start from the **normal initial camp state** (DeepSeek at railing, Claude reading at desk — no manual staging, no `[V]` toggle, and no `ForceTriggerForTest()` in the primary acceptance test!). Verify DeepSeek organically walks over when camp sits idle, triggers `PeekIn → ShiftAway → LeanCloser → SmileAndShare → SettleBack` over ~20s without fighting `CampPartnerPerformanceDirector`'s approach book-lowering logic, and any player movement intent or `SwitchToCharacterId` cancels immediately without yanking from afar or leaving limbs stuck.

- [ ] **Step 2: Run test to verify FAIL**

- [ ] **Step 3: Implement `CampReadingInteractionDirector.cs` (additive `LateUpdate` bone/gaze/book choreography)**
  Tune timing for natural comic contrast (DeepSeek leans in curiosity → Claude subtly shifts book angle away → DeepSeek follows → Claude smiles wryly and tilts book halfway toward her so both look down together). Support both spontaneous idle trigger (short initial delay in camp, cooldown between replays) and full compatibility with Free Observe (`[V]`).

- [ ] **Step 4: Run test to verify PASS and commit**
  ```bash
  git commit -m "feat(c1b): add spontaneous ~20s camp reading peek-and-share interaction"
  ```

---

### Task 6: Free Observe Mode (`[V]`) & Lightweight Photography (`[P]` / `[H]` / `[T]`)

**Files:**
- Create: `unity/Assets/_Project/Runtime/Photo/PhotoAlbumStorage.cs`
- Create: `unity/Assets/_Project/Runtime/Photo/FreeObservePhotoController.cs`
- Modify: `unity/Assets/_Project/Runtime/World/IslandAtmosphereController.cs`
- Modify: `unity/Assets/_Project/Runtime/Companion/DailyPossessionController.cs`
- Modify: `unity/Assets/_Project/Runtime/UI/DailyCompanionHudOverlay.cs`
- Test: `unity/Assets/_Project/Tests/PlayMode/PhaseCFreeObservePhotoPlayModeTests.cs`

**Interfaces:**
- Produces:
  ```csharp
  public enum PhotoMoodPreview { Default = 0, SunnyAfternoon = 1, Sunset = 2, AuroraNight = 3 }
  public sealed class PhotoAlbumStorage {
      public string SavePng(Texture2D texture, string photoId);
      public string ResolveAlbumDirectory();
  }
  public sealed class FreeObservePhotoController : MonoBehaviour {
      public bool IsActive { get; }
      public bool IsHudHidden { get; }
      public PhotoMoodPreview CurrentMood { get; }
      public void Enter();
      public void Exit();
      public void CycleMoodPreview();
      public string CaptureCleanPhotoNow(string optionalTag = null);
  }
  // On IslandAtmosphereController:
  public void SetPhotoMoodPreview(PhotoMoodPreview mood);
  ```

- [ ] **Step 1: Write failing PlayMode test for Review Focus #2 (Free Observe preserves stroll) + clean PNG capture**
  Verify:
  - Entering `[V]` during an active stroll sets `PossessedCharacterId == null`, lets both actors run autonomous/idle behavior, preserves `IsCompanionStrollActive == true`; pressing `[V]` again restores prior leader and active follow state.
  - Pressing `[T]` cycles `SunnyAfternoon → Sunset → AuroraNight`, and exiting `[V]` restores `PhotoMoodPreview.Default`.
  - Calling `CaptureCleanPhotoNow()` temporarily hides UI for the capture frame, writes a valid non-empty PNG into `Application.persistentDataPath/Album/`, and restores UI visibility afterward.

- [ ] **Step 2: Run test to verify FAIL**

- [ ] **Step 3: Implement `PhotoAlbumStorage`, `FreeObservePhotoController`, and `IslandAtmosphereController.SetPhotoMoodPreview`**
  Include bounded island roam box, `WASD` horizontal + `Q`/`E` vertical flight, `Shift` speed boost, scroll FOV (`30°–65°`), subtle camera sphere-collision check, shutter flash & SFX hook.

- [ ] **Step 4: Run test to verify PASS and commit**
  ```bash
  git commit -m "feat(c1b): add Free Observe mode, Sunset preview and clean PNG photography"
  ```

---

### Task 7: Daily Animations, DeepSeek Hair/Stance Refinement & Real Healing Audio

**Files:**
- Modify: `unity/Assets/_Project/Runtime/Audio/IslandAudioDirector.cs`
- Modify: `unity/Assets/_Project/Editor/LocalVrmLilToonMigrationTool.cs` (tune DeepSeek hair hue/highlight to soft slate-blue gradient matching prototype)
- Modify: `docs/ASSET_LEDGER.md` (log EVERY new audio/animation asset independently with 3-column license conclusions)
- Optional local-only imports under gitignored `Assets/AssetsRestricted/FreeLicensed/` (animations/audio)

- [ ] **Step 1: Survey & source licensed daily assets (zero purchases without owner approval)**
  Find CC0 / free commercial-safe healing acoustic/piano camp BGM, gentle breeze/page-turn/birdsong/shutter SFX, and compatible Humanoid daily animation clips (soft idle, relaxed walk, look-around, wave/chat). Stop and ask owner before any paid pack, account login, or external upload.

- [ ] **Step 2: Extend `IslandAudioDirector` for external `AudioClip` override + procedural fallback**
  Keep public build 100% warning-free and audible when local restricted audio clips are absent; expose `PlayPageTurn()`, `PlayShutter()`, and soft looping ambient breeze track in `CampCasual`.

- [ ] **Step 3: Refine DeepSeek `lilToon` hair color & standing silhouette tilt in `LocalVrmLilToonMigrationTool`**
  Converge overly bright cyan hair tones toward soft misty blue-gray gradient; soften idle posture stiffness.

- [ ] **Step 4: Register every sourced file in `docs/ASSET_LEDGER.md` & verify `PublicMainIsland` `RestrictedAssets=0`**

- [ ] **Step 5: Commit Task 7 (public code & ledger only)**
  ```bash
  git commit -m "feat(c1b): add external healing audio slots, daily anim hooks and ledger"
  ```

---

### Task 8: `C1b` Build Deliverable & Mandatory 6-Criteria Character Model Quality Audit

- [ ] **Step 1: Run C1b core regression suite & build `C1b` local app (`ContextIslesMainIslandDemo.app`)**
  Run Domain (`69/69`), Phase C EditMode & PlayMode, existing combat regression (`M1CombatSandboxPlayModeTests` + `M2MainIslandPlayModeTests`), and `PublicMainIsland` `RestrictedAssets=0`.
- [ ] **Step 2: Capture quick inspection views (camp duo, reading peek-and-share, close-up faces, back view, Sunset photo)**
- [ ] **Step 3: Prepare the 6-criteria Model Audit Report for owner review**
  Honestly assess DeepSeek vs Claude V3 against: (1) prototype resemblance, (2) duo quality gap, (3) facial close-up/eyes/expressions, (4) natural reading/waving/chatting posture, (5) fingers/sleeves/hair/skirt/tail/props, (6) free-orbit visual quality. Explicitly recommend whether to upgrade Claude 3D BEFORE heavy C2/C3 story expansion or proceed as planned.
- [ ] **Step 4: Deliver `C1b` playable package, changelog, playtest guide & model audit report** *(Checkpoint: confirm model upgrade decision before investing heavily in C2/C3 if Claude V3 clearly bottlenecks charm).*

---

## Sub-Phase `C2`: Pure C# Companion Domain & 《顺风的下午》3D Vignette (Tasks 9–12)

### Task 9: Pure C# `Companion/` Domain Layer & `SaveData` `v1 → v2` Migration

**Files:**
- Create: `packages/com.contextisles.domain/Runtime/Companion/CompanionMemoryState.cs`
- Create: `packages/com.contextisles.domain/Runtime/Companion/DailyVignetteModel.cs`
- Create: `packages/com.contextisles.domain/Runtime/Companion/DailyVignetteRunner.cs`
- Create: `packages/com.contextisles.domain/Runtime/Companion/BreezeAfternoonCatalog.cs`
- Modify: `packages/com.contextisles.domain/Runtime/Save/SaveSystem.cs`
- Test: `tests/DomainTests/PhaseCCompanionDomainTests.cs`

**Interfaces:**
- Produces:
  ```csharp
  public sealed class AlbumPhotoRecord { public string PhotoId; public string RelativeFileName; public string Caption; public string SceneTag; public string TakenUtcIso; }
  public sealed class CompanionMemoryData {
      public List<string> CompletedVignetteIds;
      public Dictionary<string, string> FirstCompletedUtcByVignette;
      public List<string> UnlockedCgIds;
      public List<string> VisitedLandmarkIds;
      public Dictionary<string, string> StoryChoices;
      public List<AlbumPhotoRecord> AlbumPhotos;
      public int CompanionVisitCount;
  }
  // On SaveService:
  public static bool TryMarkVignetteCompleted(SaveData data, string vignetteId, string utcIso, IDictionary<string, string> finalChoices, string unlockCgId = null);
  public static bool TryRecordPhoto(SaveData data, AlbumPhotoRecord record);
  public static bool TryMarkLandmarkVisited(SaveData data, string landmarkId);
  ```

- [ ] **Step 1: Write failing Domain tests for Review Focus #4 & #5**
  In `PhaseCCompanionDomainTests.cs`, test:
  - `SaveData.CurrentSchemaVersion == 2`.
  - Legacy `schema_version = 1` JSON loads cleanly preserving crystals/bridge/shards/clears/skill count with empty initialized `CompanionMemory`.
  - `schema_version = 3` triggers `SaveLoadStatus.UnsupportedFutureVersion` (`IsWriteProtected == true`).
  - Truncated/`schema_version = 0` JSON triggers `SaveLoadStatus.CorruptedJson`.
  - `DailyVignetteRunner`: both DeepSeek-led and Claude-led openings branch `immediate` vs `finish_page`; cancelling mid-vignette produces **zero** memory mutation and leaves prior `StoryChoices`, `FirstCompletedUtcByVignette`, and `UnlockedCgIds` untouched; replaying to completion updates `StoryChoices` to latest values while keeping the **original** `FirstCompletedUtcByVignette` and prior `AlbumPhotos`.
  - `BreezeAfternoonCatalog.PickCampCallbackLine(...)` references the latest cloud name and `pace` choice only when `"breeze_afternoon"` is completed.

- [ ] **Step 2: Run `dotnet test` to verify FAIL**
  Run: `dotnet build tests/DomainCompat/ContextIsles.Domain.csproj && dotnet test tests/DomainTests/DomainTests.csproj`

- [ ] **Step 3: Implement `Companion/*.cs` and `SaveSystem.cs` `v2` serialization (zero external JSON deps, `netstandard2.1` + C# 9.0)**

- [ ] **Step 4: Run `dotnet build && dotnet test` to verify PASS (0 warnings, 0 errors)**

- [ ] **Step 5: Commit Task 9**
  ```bash
  git add packages/com.contextisles.domain/Runtime/Companion/ packages/com.contextisles.domain/Runtime/Save/SaveSystem.cs tests/DomainTests/PhaseCCompanionDomainTests.cs
  git commit -m "feat(c2): add pure C# Companion vignette domain and SaveData v2 migration"
  ```

---

### Task 10: Perspective-Aware Invitations & 3 Optional Landmark Banter Triggers

**Files:**
- Create: `unity/Assets/_Project/Runtime/Companion/LandmarkBanterTrigger.cs`
- Create: `unity/Assets/_Project/Runtime/UI/DailyVignetteSubtitleOverlay.cs`
- Modify: `unity/Assets/_Project/Runtime/Companion/DailyPossessionController.cs`
- Modify: `unity/Assets/_Project/Editor/M4CompanionSceneSetupTool.cs`
- Test: `unity/Assets/_Project/Tests/PlayMode/PhaseCLandmarkAndInvitePlayModeTests.cs`

- [ ] **Step 1: Write failing PlayMode test**
  Verify: inviting Claude while controlling DeepSeek shows DeepSeek-initiated choices (`immediate` / `finish_page`); inviting DeepSeek while controlling Claude shows DeepSeek's classic stroll invitation with Claude's responses; walking past each of the 3 scenic landmarks triggers subtle bottom subtitle + mutual gaze **without** locking movement or hijacking camera, with per-outing cooldown.

- [ ] **Step 2: Run test to verify FAIL**

- [ ] **Step 3: Implement `LandmarkBanterTrigger.cs`, `DailyVignetteSubtitleOverlay.cs`, and wire 3 spots in `M4CompanionSceneSetupTool.cs`** (Camp sakura tree, breezy ramp edge, overlook viewing bridge/tower).

- [ ] **Step 4: Run test to verify PASS and commit**
  ```bash
  git commit -m "feat(c2): add dual-perspective invite choices and 3 optional landmark banters"
  ```

---

### Task 11: Cloud-Sea Overlook 3D Multi-Camera Vignette (`《顺风的下午》`)

**Files:**
- Create: `tools/blender/generate_phase_c_props.py` (MIT `WhaleCloud.fbx`, `OverlookWindChimeSeat.fbx`, `DeskMemoryFrame.fbx`)
- Create: `unity/Assets/_Project/Runtime/Companion/VignetteDirector.cs`
- Modify: `unity/Assets/_Project/Runtime/UI/DailyVignetteSubtitleOverlay.cs`
- Modify: `unity/Assets/_Project/Editor/M4CompanionSceneSetupTool.cs`
- Modify: `docs/ASSET_LEDGER.md`
- Test: `unity/Assets/_Project/Tests/PlayMode/PhaseCVignettePlayModeTests.cs`

**Interfaces:**
- Consumes: `DailyVignetteRunner`, `BreezeAfternoonCatalog`, `DailyPossessionController`, `SimpleOrbitCameraRig.SetCinematicOverride`, `FreeObservePhotoController.CaptureCleanPhotoNow`, `SaveService.TryMarkVignetteCompleted`.
- Produces:
  ```csharp
  public sealed class VignetteDirector : MonoBehaviour {
      public bool IsPlaying { get; }
      public bool StartVignette(string vignetteId, string initiatorId, string invitePace);
      public void AdvanceStep();
      public void SelectChoice(int choiceIndex);
      public void CancelVignette();
  }
  ```

- [ ] **Step 1: Generate MIT Blender props & register them in `docs/ASSET_LEDGER.md`**
- [ ] **Step 2: Write failing PlayMode test for Review Focus #4 (cancel never overwrites memory, completion commits cloud name & CG unlock)**
  Verify: completing once with cloud name `"顺风蓝鲸"` persists it; starting a replay, picking `"三页外的云"`, then calling `CancelVignette()` leaves `"顺风蓝鲸"` intact, clears `VignetteDirected` on both actors, and restores camera control cleanly.
- [ ] **Step 3: Implement `VignetteDirector.cs`**
  Stage establishing two-shot → reaction 3/4 angles → sky whale-cloud reveal → naming choice (4 options matching duo personalities) → natural tail/hair photo-pause moment (optional `[P]` capture) → CG unlock card (3D overlook snapshot fallback until C3 final 2D CG) → smooth return to player control.
- [ ] **Step 4: Run test to verify PASS and commit**
  ```bash
  git commit -m "feat(c2): add Cloud-Sea Overlook 3D multi-camera vignette and MIT whale cloud"
  ```

---

### Task 12: `C2` Regression Pass & Playable Local Build Deliverable

- [ ] **Step 1: Run Domain (`dotnet test`), Phase C EditMode/PlayMode, existing combat regression, and `PublicMainIsland` `RestrictedAssets=0`**
- [ ] **Step 2: Build `C2` local macOS app (`ContextIslesMainIslandDemo.app`) & deliver playtest bundle**
  Include changelog, step-by-step guide to experience both DeepSeek-led and Claude-led openings + naming + optional photo pause, and known issues.

---

## Sub-Phase `C3`: Journal, Symmetric 2D Portraits, 2D Memory CG & Cross-Session Callbacks (Tasks 13–15)

### Task 13: Symmetric DeepSeek 2D Camp Bust Import (Zero Hardcoded Personal Paths)

**Files:**
- Modify: `unity/Assets/_Project/Editor/LocalPortraitOverrideSetupTool.cs`
- Modify: `unity/Assets/_Project/Runtime/UI/CampDialogueBustOverlay.cs`
- Modify: `docs/ASSET_LEDGER.md` (add independent entry for DeepSeek `631×1120` RGBA portrait with verified provenance & license; never infer from 3D VRM license)
- Test: `unity/Assets/_Project/Tests/EditMode/M310dPortraitPackagingEditModeTests.cs`

- [ ] **Step 1: Write failing EditMode check for generic `CharacterId` portrait import & zero personal paths**
- [ ] **Step 2: Generalize `LocalPortraitOverrideSetupTool.cs` (`-characterId`, `-portraitPath`, env var, interactive picker) storing both `claude` and `deepseek` sprites under `LocalPortraitOverrides.asset` (`AssetsRestricted/CommunityNC/Portraits/deepseek_portrait.png`)**
- [ ] **Step 3: Import the verified `631×1120` DeepSeek RGBA PNG locally (via CLI flag/env var, never written into committed files)**
- [ ] **Step 4: Enable `CampDialogueBustOverlay` symmetrically for both Claude and DeepSeek single-character camp talks (keep duo vignettes free of large blocking busts)**
- [ ] **Step 5: Run EditMode privacy/packaging tests + `PublicMainIsland` `RestrictedAssets=0`, update `ASSET_LEDGER.md`, and commit**
  ```bash
  git commit -m "feat(c3): generalize local portrait importer for symmetric DeepSeek and Claude busts"
  ```

---

### Task 14: Observatory Journal (`[J]`) & 《顺风的下午》2D Commemorative CG Workflow

**Files:**
- Create: `unity/Assets/_Project/Runtime/UI/ObservatoryJournalOverlay.cs`
- Modify: `unity/Assets/_Project/Editor/ContextIslesBuildTool.cs` (stage optional local CG override for `LocalDevMainIsland` and delete `_TempLocalBuild` in `finally`)
- Modify: `unity/Assets/_Project/Editor/M4CompanionSceneSetupTool.cs`
- Modify: `docs/ASSET_LEDGER.md` (log CG drafts/final provenance, references, AI-gen record & license separately)
- Test: `unity/Assets/_Project/Tests/PlayMode/PhaseCJournalAndMemoryPlayModeTests.cs`

- [ ] **Step 1: Write failing PlayMode test for `[J]` Journal tabs**
  Verify Journal toggles cleanly via `[J]` (pauses daily mover input, resumes on `[J]`/`Esc`), displays actual PNGs from `Album/` without stretching, shows locked/unlocked commemorative CG card (using 3D overlook snapshot fallback if local 2D CG absent), and renders dual character profile cards without leaking restricted paths in Public mode.
- [ ] **Step 2: Implement `ObservatoryJournalOverlay.cs` with anime-journal aesthetic (clean parchment/navy palette, crisp CJK typography, zero dev-gray boxes)**
- [ ] **Step 3: Run 2D Commemorative CG draft workflow (owner gate)**
  Provide 2–3 compositionally distinct rough drafts matching the confirmed composition (bright warm afternoon, clear blue sky, whale cloud, DeepSeek pointing excitedly with swaying hair/skirt/tail, Claude holding closed book looking sideways with gentle helpless smile). Record owner's selected draft, polish final CG into `AssetsRestricted/CommunityNC/CG/breeze_afternoon_cg.png`, and register full provenance/AI-gen/reference/license in `docs/ASSET_LEDGER.md`. *(If awaiting owner art pick, keep 3D overlook snapshot fallback active so journal flow stays testable.)*
- [ ] **Step 4: Run Journal PlayMode test + `PublicMainIsland` `RestrictedAssets=0`, commit**
  ```bash
  git commit -m "feat(c3): add Observatory Journal overlay and commemorative CG slot"
  ```

---

### Task 15: Honest Desk Memory Prop, Cross-Session Callbacks & Full Milestone Verification

**Files:**
- Create: `unity/Assets/_Project/Runtime/Companion/CampMemoryPropPresenter.cs`
- Modify: `unity/Assets/_Project/Runtime/Companion/DailyPossessionController.cs`
- Modify: `docs/05-roadmap-and-milestones.md` & `docs/CHANGELOG.md`
- Test: `unity/Assets/_Project/Tests/PlayMode/PhaseCJournalAndMemoryPlayModeTests.cs`

- [ ] **Step 1: Write failing PlayMode test for Review Focus #4 (honest per-outing desk photo & zero-combat persistence)**
  Verify:
  - Desk frame binds strictly to `LastStoryPhotoId` of the latest completed vignette (never global `AlbumPhotos.Count > 0`): if unset or the PNG file is missing on disk, render the commemorative CG / observation record (never a fake photo label or broken white texture); taking a later ordinary scenery photo must NOT replace the vignette memory frame.
  - Cancelled replay preserves prior completion/choices while any photo snapped during the replay remains independently in the album; C1b PNGs already in `Album/` can be back-indexed without fabricating story context.
  - Full zero-combat save test via `MainIslandSaveCoordinator`: legacy `v1` save → photo → complete vignette → exit/reload → verify `v2` + preserved legacy fields + cloud name + first date + album, plus `>2` write-protection, write-failure retry, and cancel replay.
  - Camp daily dialogue callbacks quote the saved `whale_cloud_name` and `invite_pace` accurately after reloading from disk.
- [ ] **Step 2: Implement `CampMemoryPropPresenter.cs` & wire callback lines into camp chat**
- [ ] **Step 3: Execute Full C3 Milestone Gate (explicit `BuildPublicMainIslandStandalone` + privacy scan + `./tools/verify_all.sh --metal`)**
  Never treat `verify_all.sh` exit 0 as pass if Unity was skipped! Explicitly run `ContextIsles.Editor.ContextIslesBuildTool.BuildPublicMainIslandStandalone`, inspect `BuildReport` logs (`RestrictedAssets=0 / VRM=0 / Mixamo=0`), run explicit diff privacy grep (`0` personal path/session hits), verify Domain (`netstandard2.1` + `net11.0`, 0 warnings/failures), EditMode, PlayMode (all green including Phase C + existing combat regression), and 60s 1080p Apple M5 Metal benchmark (`p95 <= 16.7ms`, `onePercentLow >= 50`, `errorShaderCount == 0`).
- [ ] **Step 4: Update `docs/05-roadmap-and-milestones.md` & `docs/CHANGELOG.md`, commit, and deliver `C3` Complete Playable Local Build**
  ```bash
  git commit -m "feat(c3): add honest desk memory prop, cross-session callbacks and finalize Phase C"
  ```
  Deliver: `ContextIslesMainIslandDemo.app`, concise changelog, suggested first-session & reopen-session playtest path, known issues, and recommendations for next steps (future AI girls / live LLM slot / Claude 3D upgrade based on C1b audit).

---

## Self-Review Summary

1. **Spec coverage**: Every finalized spec decision maps to a task — Clean daily shell & Tide snapshot/restore (T1), independent residents & reading-pose preservation (T2), free-stroll & leader swap preservation (T3), earliest playable C1a & staging cleanup (T4), ~20s reading peek-and-share (T5), Free Observe `[V]` & photo `[P]`/`[H]`/`[T]` (T6), multi-channel daily audio/anims & DeepSeek hair (T7), 6-criteria model audit gate (T8), pure C# `Companion/` + `SaveData` v2 + cancel safety (T9), dual-perspective invite & 3 landmarks (T10), 3D whale-cloud vignette & naming (T11), C2 build (T12), symmetric DeepSeek `631×1120` 2D portrait (T13), Journal `[J]` & 2D CG workflow (T14), honest no-photo desk prop, cross-session callbacks & full milestone gate (T15).
2. **Step scan**: Every task specifies exact files, `Consumes`/`Produces` interfaces, failing test → run → minimal implement → pass → commit steps, zero `"TBD"` placeholders, zero bloated code transcripts.
3. **Type consistency**: `CompanionBehaviorMode`, `IslandResidentRegistry`, `IslandCharacterActor`, `DailyPossessionController`, `DailyModeCoordinator`, `CompanionActorBrain`, `CampReadingInteractionDirector`, `FreeObservePhotoController`, `PhotoAlbumStorage`, `PhotoMoodPreview`, `VignetteDirector`, `AlbumPhotoRecord`, `CompanionMemoryData`, and `SaveService.TryMarkVignetteCompleted` / `TryRecordPhoto` / `TryMarkLandmarkVisited` match identically across every task and spec section.
4. **Review Focus**: All 5 high-risk failure modes are explicitly pinned to concrete failing tests in Tasks 1, 2, 3, 6, 9, 11, 13, 14, and 15.
5. **Privacy & boundaries**: Zero personal paths, zero usernames, zero session IDs; M4 remains indefinitely frozen.

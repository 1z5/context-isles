# Changelog

All notable milestone and tuning changes for ContextIsles are recorded here (keeping `docs/01-combat-design.md` focused on frozen gameplay rules).

## M2 · `v0.0.5` Playable Floating-Island Loop & OSS Polish (2026-12-27)
- **Open-source hygiene**: Added `NOTICE` (explicit community AI-girl IP exclusion), `CONTRIBUTING.md`, `docs/CHANGELOG.md`, `docs/playtest/M1.md`, GitHub repository topics, and updated `ProjectSettings` (`1z5` / `ContextIsles`); cleaned `docs/01` §九 back into a concise rule baseline.
- **Pure C# M2 Domain**: Added `PromptModSystem` (6 mechanic-changing Prompt Mods across 3 archetypes), `ExpeditionRunState` (Camp ⇄ Compute Tide, Victory 100% / Defeat 50% + bridge kept / Abandon 0%), `SaveService` (zero-dependency `netstandard2.1` pretty JSON, atomic `.tmp` swap, `expedition_id` idempotency, unique shard collection), and Camp return/idle dialogue triggers (`dotnet test` 49/49).
- **Multi-target combat & `ZoneCollapse`**: Refactored targeting to `ICombatTarget` + `CombatTargetRegistry`, split `BossArenaNavigation` and `CombatModEffectRunner`, wired dynamic `Tab` lock-on to nearest alive target, added `Slime404` / `DriftDrone` (ground-locked telegraph) / `RuinElite` enemies, and shipped live DeepSeek `Q` 7s `FIELD_ZONE` → Claude `R` `ZoneCollapse` AoE vortex pull without stealing eligible `ChargeOrb` handoffs.
- **`MainIsland.unity` floating-island sandbox**: Multi-elevation terrain (all ramps `<= 26.6°`: Camp `+8m` with animated idle Camp Partner NPC & Tide Anchor, Meadow `0m`, Data Ruins `+4m` permanently repairing the Hard-Light Shortcut Bridge on first clear, Tower Mod Shrine `+9m`, Summit Boss Altar `+14m`, 2 Compute Shards, OOM Victory Monument), hold-`Space` Air Glider, 3-choice Mod picker & Settlement UI (pausing enemies/camera/switcher cleanly during modals), and `BuildLocalDevMainIslandStandalone` (`ContextIslesMainIslandDemo.app`).
- **Verification**: `dotnet test` 49/49, Unity EditMode 11/11, Unity PlayMode 38/38, Public standalone `RestrictedAssets=0 / VRM=0 / Mixamo=0` + `check_m0_player.py --smoke` pass, and `ContextIslesMainIslandDemo.app` headless boot smoke pass (`Source='LocalOverride'`, `Controller='Locomotion_Local'`, zero `Exception`, zero `InternalErrorShader`).

## M1 · Combat Prototype Polish (2026-12-27 · `6a0770f`)
- **Two-tier Boss break**: Regular toughness break grants `Stagger` (`2.5s / 1.25x`), while Gold Charge handoff interrupt grants `OverloadBreak` (`5.0s / 1.55x`); Boss tuned to `3600 HP / 220 toughness / 4.2 m/s` with distance-aware gap-close opener.
- **2.8s default Gold Charge**: Promoted `2.8s` to default (`F8` toggles `2.5s` challenge mode) based on 31-run automated telemetry; decoupled Golden Handoff vs Gold Interrupt banner feedback.
- **Visual & audio readability**: Translucent URP ground telegraphs with crisp outer border + expanding countdown ring, high-contrast Boss silhouette, zero-truncation 1080p HUD with dedicated action prompt row, and zero-dependency synthesized combat audio cues (`CombatAudioCuePlayer`).
- **Timing & edge-case fixes**: Restored `Animator.speed = 1f` on `F5` / dodge during local hitstop; settled same-frame payload expiry before `R`; included release-frame `unscaledDt` + `1e-5f` tolerance on `E` hold (`0.45s / 1.00s`); prevented dead-Boss `TargetMark` on Claude `E` kill; switched PlayMode hold waits to wall-clock timeouts for clean zero-VRM runs.
- **Verification**: `dotnet test` 45/45, Unity EditMode 10/10, Unity PlayMode 35/35, Public `RestrictedAssets=0`, GitHub Actions `Domain CI` green.

## M1 · Frame-Level Combat Audit & Open-Source Release (2026-12-27 · `ec5b991`)
- True collision-safe teleport strike on `R` Refactor Detonate; strike-frame synced normal damage, slash VFX, post-lunge reach, and local hitstop (`0.11–0.14s`); post-impact movement cancel & `1`/`2` switch cancel.
- Disabled VFX primitive colliders immediately before `Destroy` to eliminate same-frame camera snap; tracked & cancelled in-flight homing missiles on `F5`; added hit-confirmed HomingBarrage Token refund (`+2`/missile, max `+12`).
- Rebalanced melee Claude normals (`52/60/92`, `0.68s`) > ranged DeepSeek (`38/44/68`, `0.94s`); matched on-field speaker in `LocalPresetDialogueProvider`; added macOS auto-relock on LMB; isolated `MixamoCombatLayerBuilder` in `PreviewScene`.
- Open-sourced to `https://github.com/1z5/context-isles` under MIT with `.github/workflows/domain-ci.yml`.

## M1 · Initial CombatSandbox Vertical Slice & Fixes (2026-12-27 · `0ca47e5`..`ce4a3da`)
- Built `CombatSandbox.unity`, `CombatDamageCalculator`, `LocalPresetDialogueProvider`, OOM Construct Boss, range/blink/honest-telegraph/real-time-`E` fixes, and Mixamo 5-clip combat animation integration.

## M0 · Dual-Humanoid Foundation & Metal Benchmark Exit Gate (2026-12-27 · `1f4bd39`..`878fb04`)
- Bootstrapped Unity `6000.7.1f1` URP `17.7.0`, UniVRM `0.131.5`, lilToon `2.4.1`, pure C# `com.contextisles.domain` UPM package, public/local asset override isolation, 30/60/80/120 Hz dodge parity, `1`/`2` party switching, and 1080p 60s Apple M5 Metal benchmark (`414.38 FPS`, `P95 = 3.740 ms`, `errorShaderCount = 0`).

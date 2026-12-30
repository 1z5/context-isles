using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using ContextIsles.Domain.Combat;
using ContextIsles.Runtime.Characters;
using ContextIsles.Runtime.Combat;
using ContextIsles.Runtime.UI;
using ContextIsles.Runtime.World;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace ContextIsles.Tests.PlayMode
{
    public sealed class M310CombatConnectionPlayModeTests
    {
        private CombatEncounterController _encounter;
        private MainIslandExpeditionController _expedition;
        private ThirdPersonMover _mover;
        private PartyCharacterSwitcher _switcher;
        private BossHallucinationController _boss;
        private CombatHudController _combatHud;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            Time.captureDeltaTime = 0f;
            AsyncOperation load = SceneManager.LoadSceneAsync("MainIsland", LoadSceneMode.Single);
            while (load != null && !load.isDone) yield return null;
            yield return null;

            _encounter = UnityEngine.Object.FindAnyObjectByType<CombatEncounterController>();
            _expedition = UnityEngine.Object.FindAnyObjectByType<MainIslandExpeditionController>();
            _mover = UnityEngine.Object.FindAnyObjectByType<ThirdPersonMover>();
            _switcher = UnityEngine.Object.FindAnyObjectByType<PartyCharacterSwitcher>();
            _combatHud = UnityEngine.Object.FindAnyObjectByType<CombatHudController>();
            _boss = _encounter != null ? _encounter.Boss : null;

            Assert.That(_encounter, Is.Not.Null);
            Assert.That(_mover, Is.Not.Null);
            Assert.That(_switcher, Is.Not.Null);
            Assert.That(_boss, Is.Not.Null);

            _expedition.OverrideSavePathForTest(Path.Combine(Application.temporaryCachePath, "m310_test_save.json"));
            _expedition.StartComputeTide("exp_m310_unit");
            _encounter.SetAutoReviveOnZeroHp(true);

            // Trigger Summit first-entry engagement once so CheckBossSummitEngagement never unpauses Boss AI mid-test.
            _mover.TeleportTo(_boss.transform.position + new Vector3(0f, 0.08f, -9.0f), Vector3.forward);
            yield return null;
            yield return null;

            ResetBossStationary();
            ClearAllMarkers();
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Time.captureDeltaTime = 0f;
            if (_encounter != null) _encounter.SetInputPausedForUi(false);
            ClearAllMarkers();
            yield return null;
        }

        [UnityTest]
        public IEnumerator Claude_585mLunge_UnfoldsSmoothlyAcrossWindup_AndDodgeCancelsRemainingLunge()
        {
            Time.captureDeltaTime = 1f / 60f;
            _switcher.SwitchToIndex(1); // Claude
            yield return null;

            Vector3 bossPos = _boss.transform.position;
            _mover.TeleportTo(bossPos + new Vector3(0f, 0.08f, -5.85f), Vector3.forward);
            yield return null;

            Vector3 startPos = _mover.transform.position;
            Assert.That(_encounter.TriggerNormalAttack(), Is.True);
            yield return null; // First 1/60s frame MUST NOT snap 1.6m instantly.

            float movedFrame1 = FlatDist(startPos, _mover.transform.position);
            Assert.That(movedFrame1, Is.LessThan(0.75f), $"Lunge must unfold smoothly, not snap instantly (moved {movedFrame1:F2}m on frame 1).");

            for (int i = 0; i < 10; i++) yield return null;
            Assert.That(FlatDist(_mover.transform.position, bossPos), Is.LessThanOrEqualTo(CombatActionExecutor.ClaudeNormalReach + 0.05f));
            Assert.That(_boss.CurrentHp, Is.LessThan(_boss.MaxHp), "Expected Claude 5.85m lunge attack to connect with Boss.");

            // Dodge mid-windup must cancel remaining lunge & pending strike cleanly.
            ResetBossStationary();
            ClearAllMarkers();
            _mover.TeleportTo(bossPos + new Vector3(0f, 0.08f, -5.85f), Vector3.forward);
            yield return null;

            Assert.That(_encounter.TriggerNormalAttack(), Is.True);
            yield return null;
            Assert.That(_mover.TryTriggerDodgeProgrammatic(Vector3.left), Is.True);
            for (int i = 0; i < 10; i++) yield return null;

            Assert.That(_encounter.HasPendingNormalStrike, Is.False);
            Assert.That(_boss.CurrentHp, Is.EqualTo(_boss.MaxHp), "Dodge-cancelled attack must deal 0 damage.");
            Assert.That(CountMarkers(isHit: true), Is.EqualTo(0));
        }

        [UnityTest]
        public IEnumerator DeepSeek_9mNormal_SpawnsPalmToTargetHydroStream_AndOutOfRangeWhiffSpawnsNoHitBeam()
        {
            Time.captureDeltaTime = 1f / 60f;
            _switcher.SwitchToIndex(0); // DeepSeek
            yield return null;

            Vector3 bossPos = _boss.transform.position;
            _mover.TeleportTo(bossPos + new Vector3(0f, 0.08f, -9.0f), Vector3.forward);
            yield return null;

            ClearAllMarkers();
            Assert.That(_encounter.TriggerNormalAttack(), Is.True);
            for (int i = 0; i < 10; i++) yield return null;

            CombatStrikeVfxMarker[] markers = UnityEngine.Object.FindObjectsByType<CombatStrikeVfxMarker>(FindObjectsInactive.Exclude);
            CombatStrikeVfxMarker hit = null;
            for (int i = 0; i < markers.Length; i++)
            {
                if (markers[i].IsHit) { hit = markers[i]; break; }
            }

            Assert.That(hit, Is.Not.Null, "Expected DeepSeek 9m hit to spawn a palm-to-target hydro stream marker.");
            Assert.That(FlatDist(hit.Origin, _mover.transform.position), Is.LessThan(1.5f), "Hydro stream origin must be near DeepSeek palm.");
            Assert.That(FlatDist(hit.ImpactPoint, bossPos), Is.LessThan(1.3f), "Hydro stream impact must land on Boss surface.");
            Assert.That(_boss.CurrentHp, Is.LessThan(_boss.MaxHp));

            // 14.0m exceeds DeepSeekNormalReach (12.5m) -> clean whiff with zero hit beams.
            ResetBossStationary();
            ClearAllMarkers();
            _mover.TeleportTo(bossPos + new Vector3(0f, 0.08f, -14.0f), Vector3.forward);
            yield return null;

            Assert.That(_encounter.TriggerNormalAttack(), Is.True);
            for (int i = 0; i < 10; i++) yield return null;
            Assert.That(_boss.CurrentHp, Is.EqualTo(_boss.MaxHp));
            Assert.That(CountMarkers(isHit: true), Is.EqualTo(0), "Out-of-range DeepSeek attack must never spawn hit beam.");
        }

        [UnityTest]
        public IEnumerator Claude_Whiff_AndMidWindupTargetDeath_NeverSpawnHitImpactOrWrongTargetVfx()
        {
            Time.captureDeltaTime = 1f / 60f;
            _switcher.SwitchToIndex(1); // Claude
            yield return null;

            Vector3 bossPos = _boss.transform.position;
            _mover.TeleportTo(bossPos + new Vector3(0f, 0.08f, -6.15f), Vector3.forward);
            yield return null;

            ClearAllMarkers();
            Assert.That(_encounter.TriggerNormalAttack(), Is.True);
            for (int i = 0; i < 10; i++) yield return null;

            Assert.That(_boss.CurrentHp, Is.EqualTo(_boss.MaxHp), "6.15m whiff must leave Boss HP untouched.");
            Assert.That(CountMarkers(isHit: true), Is.EqualTo(0), "6.15m whiff must never spawn hit impact VFX.");

            // Mid-windup target death with no other target in reach must resolve as clean whiff.
            ResetBossStationary();
            ClearAllMarkers();
            _mover.TeleportTo(bossPos + new Vector3(0f, 0.08f, -2.2f), Vector3.forward);
            yield return null;

            Assert.That(_encounter.TriggerNormalAttack(), Is.True);
            yield return null;
            _boss.ApplyDamage(99999, 0f, false); // kill target mid-windup
            for (int i = 0; i < 10; i++) yield return null;

            Assert.That(CountMarkers(isHit: true), Is.EqualTo(0), "Mid-windup target death must resolve as clean whiff.");
        }

        [UnityTest]
        public IEnumerator Claude_VisibleRapier_AttachesWithZeroErrorShaders()
        {
            _switcher.SwitchToIndex(1); // Claude
            yield return null;
            yield return null;

            CharacterWeaponRig rig = _encounter.WeaponRig;
            Assert.That(rig, Is.Not.Null, "Player must have CharacterWeaponRig.");
            Assert.That(rig.ActiveWeaponRoot, Is.Not.Null, "Claude must have visible Refactor Rapier attached.");
            Assert.That(rig.BladeBase != null && rig.BladeTip != null, Is.True);
            Assert.That(Vector3.Distance(rig.BladeBase.position, rig.BladeTip.position), Is.GreaterThan(0.6f), "Rapier blade span must exceed 0.6m.");

            Renderer[] renderers = rig.ActiveWeaponRoot.GetComponentsInChildren<Renderer>(true);
            Assert.That(renderers.Length, Is.GreaterThanOrEqualTo(2));
            for (int i = 0; i < renderers.Length; i++)
            {
                Material mat = renderers[i].sharedMaterial;
                Assert.That(mat != null && mat.shader != null, Is.True, $"Weapon renderer '{renderers[i].name}' missing shader.");
                Assert.That(mat.shader.name.IndexOf("Error", StringComparison.OrdinalIgnoreCase), Is.LessThan(0),
                    $"Weapon renderer '{renderers[i].name}' uses error shader '{mat.shader.name}'.");
            }
        }

        [UnityTest]
        public IEnumerator Claude_VisibleRapierBladeTip_MatchesMeshFarthestBoundWithin25mm()
        {
            _switcher.SwitchToIndex(1); // Claude
            yield return null;
            yield return null;

            CharacterWeaponRig rig = _encounter.WeaponRig;
            Assert.That(rig, Is.Not.Null);
            Assert.That(rig.ActiveBladeRenderer, Is.Not.Null, "Expected visible blade renderer on Claude rapier.");
            Assert.That(rig.BladeBase != null && rig.BladeTip != null, Is.True);

            MeshFilter mf = rig.ActiveBladeRenderer.GetComponent<MeshFilter>();
            Assert.That(mf != null && mf.sharedMesh != null, Is.True, "Active blade renderer must have a valid MeshFilter.");

            // Measure the visible blade mesh face center farthest from BladeBase in world space.
            Bounds b = mf.sharedMesh.bounds;
            Transform bladeTr = rig.ActiveBladeRenderer.transform;
            Vector3[] faceCentersLocal =
            {
                b.center + new Vector3(b.extents.x, 0f, 0f),
                b.center - new Vector3(b.extents.x, 0f, 0f),
                b.center + new Vector3(0f, b.extents.y, 0f),
                b.center - new Vector3(0f, b.extents.y, 0f),
                b.center + new Vector3(0f, 0f, b.extents.z),
                b.center - new Vector3(0f, 0f, b.extents.z)
            };

            Vector3 baseWorld = rig.BladeBase.position;
            Vector3 farthestVisibleTipWorld = bladeTr.TransformPoint(faceCentersLocal[0]);
            float maxDistFromBase = Vector3.Distance(baseWorld, farthestVisibleTipWorld);
            for (int i = 1; i < faceCentersLocal.Length; i++)
            {
                Vector3 candidate = bladeTr.TransformPoint(faceCentersLocal[i]);
                float d = Vector3.Distance(baseWorld, candidate);
                if (d > maxDistFromBase)
                {
                    maxDistFromBase = d;
                    farthestVisibleTipWorld = candidate;
                }
            }

            float tipMismatch = Vector3.Distance(farthestVisibleTipWorld, rig.BladeTip.position);
            Assert.That(tipMismatch, Is.LessThan(0.025f),
                $"BladeTip socket must coincide with visible rapier blade tip within 2.5cm (mismatch={tipMismatch:F4}m).");

            Vector3 visibleDir = (farthestVisibleTipWorld - baseWorld).normalized;
            Vector3 socketDir = (rig.BladeTip.position - baseWorld).normalized;
            Assert.That(Vector3.Dot(visibleDir, socketDir), Is.GreaterThan(0.99f),
                "BladeTip direction must match visible blade orientation (must not be inverted).");
        }

        [UnityTest]
        public IEnumerator Claude_FastSwing_RetainsBladeTrailVertices_AndClearsOnSwitchDodgeCancel()
        {
            Time.captureDeltaTime = 1f / 60f;
            _switcher.SwitchToIndex(1); // Claude
            yield return null;
            yield return null;

            Vector3 bossPos = _boss.transform.position;
            _mover.TeleportTo(bossPos + new Vector3(0f, 0.08f, -2.20f), Vector3.forward);
            yield return null;

            WeaponBladeTrail trail = _encounter.WeaponRig.BladeTrail;
            Assert.That(trail, Is.Not.Null, "Claude WeaponRig must expose WeaponBladeTrail.");

            Assert.That(_encounter.TriggerNormalAttack(), Is.True);
            int maxVerts = 0;
            int nonEmptyFrames = 0;
            bool sawNonEmpty = false;
            bool droppedToZeroWhileEmitting = false;

            for (int f = 0; f < 16; f++)
            {
                yield return null;
                int vc = trail.ActiveVertexCount;
                if (vc > 0)
                {
                    sawNonEmpty = true;
                    nonEmptyFrames++;
                    if (vc > maxVerts) maxVerts = vc;
                }
                else if (sawNonEmpty && trail.IsEmitting)
                {
                    droppedToZeroWhileEmitting = true;
                }
            }

            Assert.That(maxVerts, Is.GreaterThanOrEqualTo(4), $"Expected active blade trail vertices during fast swing (maxVerts={maxVerts}).");
            Assert.That(nonEmptyFrames, Is.GreaterThanOrEqualTo(4), $"Blade trail must persist across strike frames (nonEmptyFrames={nonEmptyFrames}).");
            Assert.That(droppedToZeroWhileEmitting, Is.False, "Fast swing must NOT wipe out blade trail vertices mid-swing.");

            // 1. Dodge must clear trail immediately.
            ResetBossStationary();
            _mover.TeleportTo(bossPos + new Vector3(0f, 0.08f, -2.20f), Vector3.forward);
            yield return null;
            Assert.That(_encounter.TriggerNormalAttack(), Is.True);
            for (int f = 0; f < 10 && trail.ActiveVertexCount == 0; f++) yield return null;
            Assert.That(trail.ActiveVertexCount, Is.GreaterThan(0), "Expected active trail before dodge cancel.");
            Assert.That(_mover.TryTriggerDodgeProgrammatic(Vector3.left), Is.True);
            yield return null;
            Assert.That(trail.ActiveVertexCount, Is.EqualTo(0), "Dodge must clear blade trail vertices cleanly.");

            // 2. UI pause / attack cancel must clear trail immediately.
            ResetBossStationary();
            _mover.TeleportTo(bossPos + new Vector3(0f, 0.08f, -2.20f), Vector3.forward);
            yield return null;
            Assert.That(_encounter.TriggerNormalAttack(), Is.True);
            for (int f = 0; f < 10 && trail.ActiveVertexCount == 0; f++) yield return null;
            Assert.That(trail.ActiveVertexCount, Is.GreaterThan(0), "Expected active trail before cancel.");
            _encounter.SetInputPausedForUi(true);
            yield return null;
            Assert.That(trail.ActiveVertexCount, Is.EqualTo(0), "Attack cancel / UI pause must clear blade trail cleanly.");
            _encounter.SetInputPausedForUi(false);

            // 3. Character switch must clear trail cleanly.
            ResetBossStationary();
            _mover.TeleportTo(bossPos + new Vector3(0f, 0.08f, -2.20f), Vector3.forward);
            yield return null;
            Assert.That(_encounter.TriggerNormalAttack(), Is.True);
            for (int f = 0; f < 10 && trail.ActiveVertexCount == 0; f++) yield return null;
            Assert.That(trail.ActiveVertexCount, Is.GreaterThan(0), "Expected active trail before character switch.");
            _switcher.SwitchToIndex(0); // DeepSeek
            yield return null;
            WeaponBladeTrail[] remainingTrails = UnityEngine.Object.FindObjectsByType<WeaponBladeTrail>(FindObjectsInactive.Exclude);
            for (int i = 0; i < remainingTrails.Length; i++)
            {
                Assert.That(remainingTrails[i].ActiveVertexCount, Is.EqualTo(0), "Character switch must leave zero stale blade trail vertices.");
            }
        }

        [UnityTest]
        public IEnumerator Claude_585mFlyingCrescent_SpawnsMidWindup_AndCancelsCleanlyOnDodgeOrTargetDeath()
        {
            Time.captureDeltaTime = 1f / 60f;
            _switcher.SwitchToIndex(1); // Claude
            yield return null;

            Vector3 bossPos = _boss.transform.position;
            _mover.TeleportTo(bossPos + new Vector3(0f, 0.08f, -5.85f), Vector3.forward);
            yield return null;

            // 1. Mid-range 5.85m hit launches a single Option C flying crescent in late windup with zero premature damage.
            ClearAllMarkers();
            Assert.That(_encounter.TriggerNormalAttack(), Is.True);
            bool sawCrescentPreImpact = false;
            for (int f = 0; f < 12; f++)
            {
                yield return null;
                FlyingSwordCrescent[] crescents = UnityEngine.Object.FindObjectsByType<FlyingSwordCrescent>(FindObjectsInactive.Exclude);
                if (_encounter.HasPendingNormalStrike)
                {
                    Assert.That(_boss.CurrentHp, Is.EqualTo(_boss.MaxHp), "Flying crescent windup must deal zero premature damage.");
                    if (crescents.Length > 0)
                    {
                        Assert.That(crescents.Length, Is.EqualTo(1), "Option C must launch a single flying crescent.");
                        sawCrescentPreImpact = true;
                    }
                }
            }

            Assert.That(sawCrescentPreImpact, Is.True, "Expected Claude 5.85m strike to spawn Option C FlyingSwordCrescent during late windup.");
            Assert.That(_boss.CurrentHp, Is.LessThan(_boss.MaxHp), "Claude 5.85m strike must deal damage on resolution frame.");

            // 2. Mid-windup dodge cancels active flying crescent immediately with zero premature damage.
            ResetBossStationary();
            ClearAllMarkers();
            _mover.TeleportTo(bossPos + new Vector3(0f, 0.08f, -5.85f), Vector3.forward);
            yield return null;

            Assert.That(_encounter.TriggerNormalAttack(), Is.True);
            bool spawnedBeforeDodge = false;
            for (int f = 0; f < 8 && _encounter.HasPendingNormalStrike; f++)
            {
                yield return null;
                if (UnityEngine.Object.FindObjectsByType<FlyingSwordCrescent>(FindObjectsInactive.Exclude).Length > 0)
                {
                    spawnedBeforeDodge = true;
                    break;
                }
            }

            Assert.That(spawnedBeforeDodge, Is.True, "Expected flying crescent to spawn before mid-windup dodge test.");
            Assert.That(_boss.CurrentHp, Is.EqualTo(_boss.MaxHp), "No damage may occur before strike resolution.");
            Assert.That(_mover.TryTriggerDodgeProgrammatic(Vector3.left), Is.True);
            yield return null;
            Assert.That(UnityEngine.Object.FindObjectsByType<FlyingSwordCrescent>(FindObjectsInactive.Exclude).Length, Is.EqualTo(0),
                "Dodge mid-windup must cancel FlyingSwordCrescent immediately.");
            for (int f = 0; f < 10; f++) yield return null;
            Assert.That(_boss.CurrentHp, Is.EqualTo(_boss.MaxHp), "Dodge-cancelled flying crescent must deal zero damage.");
            Assert.That(CountMarkers(isHit: true), Is.EqualTo(0));

            // 3. Mid-windup target death cancels active flying crescent cleanly.
            ResetBossStationary();
            ClearAllMarkers();
            _mover.TeleportTo(bossPos + new Vector3(0f, 0.08f, -5.85f), Vector3.forward);
            yield return null;

            Assert.That(_encounter.TriggerNormalAttack(), Is.True);
            bool spawnedBeforeDeath = false;
            for (int f = 0; f < 8 && _encounter.HasPendingNormalStrike; f++)
            {
                yield return null;
                if (UnityEngine.Object.FindObjectsByType<FlyingSwordCrescent>(FindObjectsInactive.Exclude).Length > 0)
                {
                    spawnedBeforeDeath = true;
                    break;
                }
            }

            Assert.That(spawnedBeforeDeath, Is.True, "Expected flying crescent to spawn before target death test.");
            _boss.ApplyDamage(99999, 0f, false);
            yield return null;
            yield return null;
            Assert.That(UnityEngine.Object.FindObjectsByType<FlyingSwordCrescent>(FindObjectsInactive.Exclude).Length, Is.EqualTo(0),
                "Target death mid-windup must cancel FlyingSwordCrescent cleanly.");
            for (int f = 0; f < 8; f++) yield return null;
            Assert.That(CountMarkers(isHit: true), Is.EqualTo(0));

            // 4. 6.15m whiff never spawns a flying crescent.
            ResetBossStationary();
            ClearAllMarkers();
            _mover.TeleportTo(bossPos + new Vector3(0f, 0.08f, -6.15f), Vector3.forward);
            yield return null;

            Assert.That(_encounter.TriggerNormalAttack(), Is.True);
            for (int f = 0; f < 10; f++)
            {
                yield return null;
                Assert.That(UnityEngine.Object.FindObjectsByType<FlyingSwordCrescent>(FindObjectsInactive.Exclude).Length, Is.EqualTo(0),
                    "6.15m whiff must NEVER launch a FlyingSwordCrescent.");
            }

            Assert.That(_boss.CurrentHp, Is.EqualTo(_boss.MaxHp));
        }

        [UnityTest]
        public IEnumerator EnemiesAndBoss_UseStylizedToonShader_WithZeroErrorShaders_AndTriggerHitDeformAndRingRecoil()
        {
            Time.captureDeltaTime = 1f / 60f;
            yield return null;

            IslandEnemyAgent slime = null;
            IReadOnlyList<IslandEnemyAgent> enemies = _expedition.ActiveEnemies;
            for (int i = 0; i < enemies.Count; i++)
            {
                if (enemies[i] != null && enemies[i].IsAlive && enemies[i].Kind == IslandEnemyKind.Slime404)
                {
                    slime = enemies[i];
                    break;
                }
            }

            Assert.That(slime, Is.Not.Null, "Expected live Slime404 in Meadow after StartComputeTide.");

            Renderer slimeBody = FindNamedChildRenderer(slime.transform, "SlimeBody", "SlimeDome");
            Assert.That(slimeBody, Is.Not.Null, "Slime404 must have a visible body renderer.");
            AssertStylizedToonShader(slimeBody, "Slime404 body");
            AssertZeroErrorShaders(slime.transform, "Slime404");

            Renderer bossCore = FindNamedChildRenderer(_boss.transform, "BossCore");
            Assert.That(bossCore, Is.Not.Null, "Boss must have a visible BossCore renderer.");
            AssertStylizedToonShader(bossCore, "BossCore");
            AssertZeroErrorShaders(_boss.transform, "Boss_OOMConstruct");

            // Directional hit squash deformation triggers cleanly on Slime404.
            Assert.That(slime.ActiveHitDeformMagnitude, Is.LessThanOrEqualTo(0.001f));
            slime.ApplyDamage(24, 12f, false);
            Assert.That(slime.ActiveHitDeformMagnitude, Is.GreaterThan(0.05f),
                "Slime404 hit must trigger ActiveHitDeformMagnitude > 0.");

            // Outer ring angular recoil triggers cleanly on Boss.
            Assert.That(_boss.ActiveRingRecoilMagnitude, Is.LessThanOrEqualTo(0.001f));
            _boss.ApplyDamage(35, 18f, false);
            Assert.That(_boss.ActiveRingRecoilMagnitude, Is.GreaterThan(0.05f),
                "Boss hit must trigger ActiveRingRecoilMagnitude > 0.");
        }

        [UnityTest]
        public IEnumerator CombatHudController_ComputeBannerBoxHeight_ExpandsForLongBossBannerWithoutClipping()
        {
            Time.captureDeltaTime = 1f / 60f;
            Assert.That(_combatHud, Is.Not.Null, "MainIsland must have CombatHudController.");
            yield return null;

            Assert.That(_combatHud.ComputeBannerBoxHeight(string.Empty), Is.EqualTo(0f));

            float shortHeight = _combatHud.ComputeBannerBoxHeight("重构引爆 (240)");
            Assert.That(shortHeight, Is.GreaterThanOrEqualTo(38f));
            Assert.That(shortHeight, Is.LessThanOrEqualTo(48f), $"Short single-line banner height unexpectedly tall: {shortHeight:F1}");

            const string longBossBanner = "Boss 过载外壳减伤（未破防普攻降低）！金光蓄力时请按 [E] 铺水核再按 [R] 接力打断进过载破防！";
            float longHeight = _combatHud.ComputeBannerBoxHeight(longBossBanner);
            Assert.That(longHeight, Is.GreaterThan(shortHeight),
                $"Long Boss banner must expand taller than single-line banner ({longHeight:F1} vs {shortHeight:F1}).");
            Assert.That(longHeight, Is.GreaterThanOrEqualTo(58f),
                $"Long multi-line Boss banner height must fit 2+ lines without clipping (got {longHeight:F1}).");

            // Verify CombatAudioCuePlayer capture hook fires in batchmode & exports valid WAV clips.
            CombatAudioCuePlayer audioPlayer = UnityEngine.Object.FindAnyObjectByType<CombatAudioCuePlayer>();
            Assert.That(audioPlayer, Is.Not.Null);
            var recordedCues = new List<string>();
            Action<string, float> onCue = (name, vol) =>
            {
                if (!string.IsNullOrEmpty(name) && vol > 0f) recordedCues.Add(name);
            };
            audioPlayer.CuePlayed += onCue;
            try
            {
                _switcher.SwitchToIndex(0);
                _mover.TeleportTo(_boss.transform.position + new Vector3(0f, 0.08f, -9.0f), Vector3.forward);
                yield return null;
                Assert.That(_encounter.TriggerNormalAttack(), Is.True);
                for (int i = 0; i < 12; i++) yield return null;
                Assert.That(recordedCues.Count, Is.GreaterThanOrEqualTo(2),
                    $"Expected cast + hit cues via CombatAudioCuePlayer.CuePlayed, got: {string.Join(", ", recordedCues)}");
            }
            finally
            {
                audioPlayer.CuePlayed -= onCue;
            }

            string wavDir = Path.Combine(Application.temporaryCachePath, "m310_wav_test_" + Guid.NewGuid().ToString("N"));
            try
            {
                audioPlayer.ExportAllClipsAsWav(wavDir);
                string[] wavs = Directory.GetFiles(wavDir, "*.wav");
                Assert.That(wavs.Length, Is.GreaterThanOrEqualTo(10), "ExportAllClipsAsWav must emit procedural combat WAV clips.");
                Assert.That(new FileInfo(wavs[0]).Length, Is.GreaterThan(100), "Exported WAV clip must contain valid PCM samples.");
            }
            finally
            {
                if (Directory.Exists(wavDir)) Directory.Delete(wavDir, true);
            }
        }

        [UnityTest]
        public IEnumerator CombatActionPromptResolver_CoversAllSevenStates_WithUnifiedTopBottomAndZeroTofuGlyphs()
        {
            Time.captureDeltaTime = 1f / 60f;
            yield return null;

            // 1. Claude active, no orb, Boss Gold Charge -> must tell player to switch to DeepSeek [1], never press E on Claude.
            CombatPromptOutput s1 = CombatActionPromptResolver.Resolve(new CombatPromptInput
            {
                ActiveCharacterId = CharacterIds.Claude,
                EligiblePayload = null,
                TokenCurrent = 50,
                SkillETokenCost = 15,
                BurstQTokenCost = 60,
                BurstQReady = false,
                TargetInGoldTelegraph = true,
                TargetIsBoss = true,
                GoldRemainingSeconds = 2.0f
            });
            Assert.That(s1.TopActionText, Does.Contain("[1] 切蓝鲸娘"));
            Assert.That(s1.BottomActionText, Does.Contain("[1] 切蓝鲸娘"));
            Assert.That(s1.HighlightsInterruptR, Is.False);
            AssertNoTofu(s1);

            // 2. Claude active with TargetMark (NOT ChargeOrb), Boss Gold Charge -> must STILL direct switch [1], never [R] interrupt!
            var mark = new ContextPayload(10, PayloadType.TargetMark, CharacterIds.Claude, "claude_sonnet", EffortTier.Low, 6.0f, 0f, 2, 6, new[] { 1001 });
            CombatPromptOutput s2 = CombatActionPromptResolver.Resolve(new CombatPromptInput
            {
                ActiveCharacterId = CharacterIds.Claude,
                EligiblePayload = mark,
                TokenCurrent = 50,
                SkillETokenCost = 15,
                BurstQTokenCost = 60,
                TargetInGoldTelegraph = true,
                TargetIsBoss = true,
                GoldRemainingSeconds = 2.0f
            });
            Assert.That(s2.TopActionText, Does.Contain("[1] 切蓝鲸娘"));
            Assert.That(s2.BottomActionText, Does.Contain("[1] 切蓝鲸娘"));
            Assert.That(s2.HighlightsInterruptR, Is.False);
            AssertNoTofu(s2);

            // 3. DeepSeek active, no orb, Boss Gold Charge -> [E] 铺水核 -> [R] 打断金光.
            CombatPromptOutput s3 = CombatActionPromptResolver.Resolve(new CombatPromptInput
            {
                ActiveCharacterId = CharacterIds.DeepSeek,
                EligiblePayload = null,
                TokenCurrent = 50,
                SkillETokenCost = 15,
                BurstQTokenCost = 60,
                TargetInGoldTelegraph = true,
                TargetIsBoss = true,
                GoldRemainingSeconds = 2.0f
            });
            Assert.That(s3.TopActionText, Does.Contain("[E] 铺水核"));
            Assert.That(s3.BottomActionText, Does.Contain("[E] 铺水核"));
            AssertNoTofu(s3);

            // 4. ChargeOrb active during Gold Charge -> [R] 接力打断金光 regardless of active character.
            var orb = new ContextPayload(11, PayloadType.ChargeOrb, CharacterIds.DeepSeek, "deepseek_r1", EffortTier.Low, 2.5f, 0.5f, targetEntityIds: new[] { 1001 });
            CombatPromptOutput s4 = CombatActionPromptResolver.Resolve(new CombatPromptInput
            {
                ActiveCharacterId = CharacterIds.Claude,
                EligiblePayload = orb,
                TokenCurrent = 10,
                SkillETokenCost = 15,
                BurstQTokenCost = 60,
                TargetInGoldTelegraph = true,
                TargetIsBoss = true,
                GoldRemainingSeconds = 1.0f
            });
            Assert.That(s4.TopActionText, Does.Contain("[R] 接力打断金光"));
            Assert.That(s4.BottomActionText, Does.Contain("[R] 接力打断金光"));
            Assert.That(s4.HighlightsInterruptR, Is.True);
            AssertNoTofu(s4);

            // 5. Boss Broken @ 55 Token (Q NOT ready) -> must show break countdown and NEVER suggest [Q].
            CombatPromptOutput s5 = CombatActionPromptResolver.Resolve(new CombatPromptInput
            {
                ActiveCharacterId = CharacterIds.Claude,
                EligiblePayload = null,
                TokenCurrent = 55,
                SkillETokenCost = 15,
                BurstQTokenCost = 60,
                BurstQReady = false,
                TargetBroken = true,
                TargetIsBoss = true,
                TargetBreakKind = BossBreakKind.OverloadBreak,
                BreakRemainingSeconds = 4.6f
            });
            Assert.That(s5.TopActionText, Does.Contain("过载破防"));
            Assert.That(s5.TopActionText, Does.Not.Contain("Q"));
            AssertNoTofu(s5);

            // 6. Boss Broken @ 60 Token (Q ready) -> recommends [Q].
            CombatPromptOutput s6 = CombatActionPromptResolver.Resolve(new CombatPromptInput
            {
                ActiveCharacterId = CharacterIds.Claude,
                EligiblePayload = null,
                TokenCurrent = 60,
                SkillETokenCost = 15,
                BurstQTokenCost = 60,
                BurstQReady = true,
                TargetBroken = true,
                TargetIsBoss = true,
                TargetBreakKind = BossBreakKind.OverloadBreak,
                BreakRemainingSeconds = 4.2f
            });
            Assert.That(s6.TopActionText, Does.Contain("过载破防"));
            Assert.That(s6.TopActionText, Does.Contain("[Q]"));
            AssertNoTofu(s6);

            // 7. Elite Gold Charge with Claude active + low-token/too-late evade fallbacks (Boss vs Elite).
            CombatPromptOutput s7EliteClaude = CombatActionPromptResolver.Resolve(new CombatPromptInput
            {
                ActiveCharacterId = CharacterIds.Claude,
                EligiblePayload = null,
                TokenCurrent = 50,
                SkillETokenCost = 15,
                BurstQTokenCost = 60,
                TargetInGoldTelegraph = true,
                TargetIsBoss = false,
                GoldRemainingSeconds = 2.2f
            });
            Assert.That(s7EliteClaude.TopActionText, Does.Contain("[1] 切蓝鲸娘"));
            Assert.That(s7EliteClaude.BottomActionText, Does.Contain("[1] 切蓝鲸娘"));
            AssertNoTofu(s7EliteClaude);

            CombatPromptOutput s7BossEvade = CombatActionPromptResolver.Resolve(new CombatPromptInput
            {
                ActiveCharacterId = CharacterIds.DeepSeek,
                EligiblePayload = null,
                TokenCurrent = 5,
                SkillETokenCost = 15,
                TargetInGoldTelegraph = true,
                TargetIsBoss = true,
                GoldRemainingSeconds = 2.0f
            });
            Assert.That(s7BossEvade.TopActionText, Does.Contain("躲柱后掩体"));
            AssertNoTofu(s7BossEvade);

            CombatPromptOutput s7EliteEvade = CombatActionPromptResolver.Resolve(new CombatPromptInput
            {
                ActiveCharacterId = CharacterIds.Claude,
                EligiblePayload = null,
                TokenCurrent = 50,
                SkillETokenCost = 15,
                TargetInGoldTelegraph = true,
                TargetIsBoss = false,
                GoldRemainingSeconds = 0.3f
            });
            Assert.That(s7EliteEvade.TopActionText, Does.Contain("[Shift] 闪避避险"));
            AssertNoTofu(s7EliteEvade);

            // Live CombatHudController integration check (Claude gold charge + Broken @ 55 Token + ClearFloatingDamageNumbers).
            Assert.That(_combatHud, Is.Not.Null);
            _switcher.SwitchToIndex(1); // Claude
            _boss.ForceTelegraphForTest(BossCombatState.GoldChargeTelegraph, 2.8f);
            yield return null;
            CombatPromptOutput liveGold = _combatHud.ResolveCurrentCombatPrompt();
            Assert.That(liveGold.TopActionText, Does.Contain("[1] 切蓝鲸娘"));
            Assert.That(liveGold.BottomActionText, Does.Contain("[1] 切蓝鲸娘"));
            AssertNoTofu(liveGold);

            _encounter.TokenPool.ResetToBaseline();
            _encounter.TokenPool.GainFromNormalSwing(1); // 55 Token
            _boss.ForceTelegraphForTest(BossCombatState.Broken, 4.5f);
            yield return null;
            CombatPromptOutput liveBroken55 = _combatHud.ResolveCurrentCombatPrompt();
            Assert.That(liveBroken55.TopActionText, Does.Contain("过载破防"));
            Assert.That(liveBroken55.TopActionText, Does.Not.Contain("Q"));
            AssertNoTofu(liveBroken55);

            Assert.DoesNotThrow(() => _combatHud.ClearFloatingDamageNumbers());
            Assert.That(_combatHud.ActiveBannerText, Does.Not.Contain("⚠"));
        }

        [UnityTest]
        public IEnumerator CombatActionPromptResolver_LowTokenAndClaudeBurstOutOfRange_GiveTruthfulPrompts()
        {
            Time.captureDeltaTime = 1f / 60f;
            yield return null;

            // 1. 0 Token / low Token (< 15), no orb, normal state -> "普攻回 Token" (must NOT suggest [E] or [Q]).
            CombatPromptOutput lowNormalDeep = CombatActionPromptResolver.Resolve(new CombatPromptInput
            {
                ActiveCharacterId = CharacterIds.DeepSeek,
                EligiblePayload = null,
                TokenCurrent = 0,
                SkillETokenCost = 15,
                BurstQTokenCost = 60,
                BurstQReady = false
            });
            Assert.That(lowNormalDeep.BottomActionText, Does.Contain("普攻回 Token"));
            Assert.That(lowNormalDeep.BottomActionText, Does.Not.Contain("[E]"));
            Assert.That(lowNormalDeep.BottomActionText, Does.Not.Contain("[Q]"));
            AssertNoTofu(lowNormalDeep);

            CombatPromptOutput lowNormalClaude = CombatActionPromptResolver.Resolve(new CombatPromptInput
            {
                ActiveCharacterId = CharacterIds.Claude,
                EligiblePayload = null,
                TokenCurrent = 10,
                SkillETokenCost = 15,
                BurstQTokenCost = 60,
                BurstQReady = false
            });
            Assert.That(lowNormalClaude.BottomActionText, Does.Contain("普攻回 Token"));
            Assert.That(lowNormalClaude.BottomActionText, Does.Not.Contain("[E]"));
            AssertNoTofu(lowNormalClaude);

            // 2. 0 Token / low Token (< 15), no orb, Broken Boss -> top & bottom recommend "普攻回 Token" (NO [E], NO [Q]).
            CombatPromptOutput lowBroken = CombatActionPromptResolver.Resolve(new CombatPromptInput
            {
                ActiveCharacterId = CharacterIds.DeepSeek,
                EligiblePayload = null,
                TokenCurrent = 5,
                SkillETokenCost = 15,
                BurstQTokenCost = 60,
                BurstQReady = false,
                TargetBroken = true,
                TargetIsBoss = true,
                TargetBreakKind = BossBreakKind.OverloadBreak,
                BreakRemainingSeconds = 4.2f
            });
            Assert.That(lowBroken.TopActionText, Does.Contain("普攻回 Token"));
            Assert.That(lowBroken.TopActionText, Does.Not.Contain("[E]"));
            Assert.That(lowBroken.TopActionText, Does.Not.Contain("[Q]"));
            Assert.That(lowBroken.BottomActionText, Does.Contain("普攻回 Token"));
            Assert.That(lowBroken.BottomActionText, Does.Not.Contain("[E]"));
            AssertNoTofu(lowBroken);

            // 3. Broken Boss + Claude active + 60 Token + Q ready at 12m (> 9m ClaudeBurstMaxRange) -> "靠近再放 [Q]".
            CombatPromptOutput claudeFarQ = CombatActionPromptResolver.Resolve(new CombatPromptInput
            {
                ActiveCharacterId = CharacterIds.Claude,
                EligiblePayload = null,
                TokenCurrent = 60,
                SkillETokenCost = 15,
                BurstQTokenCost = 60,
                BurstQReady = true,
                TargetBroken = true,
                TargetIsBoss = true,
                TargetBreakKind = BossBreakKind.OverloadBreak,
                BreakRemainingSeconds = 4.0f,
                TargetDistanceMeters = 12.0f
            });
            Assert.That(claudeFarQ.TopActionText, Does.Contain("靠近再放 [Q]"));
            AssertNoTofu(claudeFarQ);

            // 4. Same state at 6m (<= 9m ClaudeBurstMaxRange) -> recommends immediate [Q].
            CombatPromptOutput claudeNearQ = CombatActionPromptResolver.Resolve(new CombatPromptInput
            {
                ActiveCharacterId = CharacterIds.Claude,
                EligiblePayload = null,
                TokenCurrent = 60,
                SkillETokenCost = 15,
                BurstQTokenCost = 60,
                BurstQReady = true,
                TargetBroken = true,
                TargetIsBoss = true,
                TargetBreakKind = BossBreakKind.OverloadBreak,
                BreakRemainingSeconds = 4.0f,
                TargetDistanceMeters = 6.0f
            });
            Assert.That(claudeNearQ.TopActionText, Does.Contain("[Q]"));
            Assert.That(claudeNearQ.TopActionText, Does.Not.Contain("靠近"));
            AssertNoTofu(claudeNearQ);

            // 5. Live HUD integration: Claude at 12m vs 6m from Broken Boss with 60 Token, and 0 Token Broken Boss.
            Assert.That(_combatHud, Is.Not.Null);
            _switcher.SwitchToIndex(1); // Claude
            _encounter.TokenPool.ResetToBaseline();
            _encounter.TokenPool.GainFromNormalSwing(3); // 50 -> 60 Token
            _boss.ForceTelegraphForTest(BossCombatState.Broken, 4.5f);

            _mover.TeleportTo(_boss.transform.position + new Vector3(0f, 0.08f, -12.0f), Vector3.forward);
            yield return null;
            CombatPromptOutput liveFar = _combatHud.ResolveCurrentCombatPrompt();
            Assert.That(liveFar.TopActionText, Does.Contain("靠近再放 [Q]"));

            _mover.TeleportTo(_boss.transform.position + new Vector3(0f, 0.08f, -6.0f), Vector3.forward);
            yield return null;
            CombatPromptOutput liveNear = _combatHud.ResolveCurrentCombatPrompt();
            Assert.That(liveNear.TopActionText, Does.Contain("[Q]"));
            Assert.That(liveNear.TopActionText, Does.Not.Contain("靠近"));

            // Drain Token below 15 (spend 50 from 60 -> 10 Token < 15) -> live HUD recommends "普攻回 Token", not [E] or [Q].
            Assert.That(_encounter.TokenPool.TrySpend(50), Is.True);
            yield return null;
            CombatPromptOutput liveLow = _combatHud.ResolveCurrentCombatPrompt();
            Assert.That(liveLow.TopActionText, Does.Contain("普攻回 Token"));
            Assert.That(liveLow.TopActionText, Does.Not.Contain("[E]"));
            Assert.That(liveLow.TopActionText, Does.Not.Contain("[Q]"));
            Assert.That(liveLow.BottomActionText, Does.Contain("普攻回 Token"));
            Assert.That(liveLow.BottomActionText, Does.Not.Contain("[E]"));
        }

        private static void AssertNoTofu(in CombatPromptOutput output)
        {
            Assert.That(output.TopActionText, Does.Not.Contain("⚠"));
            Assert.That(output.BottomActionText, Does.Not.Contain("⚠"));
        }

        private void ResetBossStationary()
        {
            _encounter.SoftResetCombatState();
            _encounter.SetInputPausedForUi(false);
            _boss.ResetEncounter();
            _boss.SetSleeping(false);
            _boss.SetUiPaused(false);
            _boss.PauseAiForTest(true);
        }

        private static Renderer FindNamedChildRenderer(Transform root, params string[] names)
        {
            Renderer[] all = root.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < all.Length; i++)
            {
                for (int n = 0; n < names.Length; n++)
                {
                    if (string.Equals(all[i].name, names[n], StringComparison.Ordinal))
                    {
                        return all[i];
                    }
                }
            }

            return null;
        }

        private static void AssertStylizedToonShader(Renderer renderer, string label)
        {
            Material mat = renderer.sharedMaterial;
            Assert.That(mat != null && mat.shader != null, Is.True, $"{label} missing material/shader.");
            string shaderName = mat.shader.name;
            Assert.That(shaderName.IndexOf("Error", StringComparison.OrdinalIgnoreCase), Is.LessThan(0),
                $"{label} uses Error shader '{shaderName}'.");
            Assert.That(shaderName.IndexOf("Unlit", StringComparison.OrdinalIgnoreCase), Is.LessThan(0),
                $"{label} must use non-Unlit stylized toon shader (found '{shaderName}').");
            Assert.That(shaderName, Is.EqualTo("ContextIsles/StylizedEnemyToon"),
                $"{label} expected ContextIsles/StylizedEnemyToon shader.");
        }

        private static void AssertZeroErrorShaders(Transform root, string label)
        {
            Renderer[] all = root.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < all.Length; i++)
            {
                Material mat = all[i].sharedMaterial;
                if (mat == null || mat.shader == null) continue;
                Assert.That(mat.shader.name.IndexOf("Error", StringComparison.OrdinalIgnoreCase), Is.LessThan(0),
                    $"{label} child '{all[i].name}' uses error shader '{mat.shader.name}'.");
            }
        }

        private static int CountMarkers(bool isHit)
        {
            CombatStrikeVfxMarker[] all = UnityEngine.Object.FindObjectsByType<CombatStrikeVfxMarker>(FindObjectsInactive.Exclude);
            int c = 0;
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i].IsHit == isHit) c++;
            }
            return c;
        }

        private static void ClearAllMarkers()
        {
            CombatStrikeVfxMarker[] all = UnityEngine.Object.FindObjectsByType<CombatStrikeVfxMarker>(FindObjectsInactive.Exclude);
            for (int i = 0; i < all.Length; i++)
            {
                UnityEngine.Object.Destroy(all[i].gameObject);
            }

            FlyingSwordCrescent[] crescents = UnityEngine.Object.FindObjectsByType<FlyingSwordCrescent>(FindObjectsInactive.Exclude);
            for (int i = 0; i < crescents.Length; i++)
            {
                UnityEngine.Object.Destroy(crescents[i].gameObject);
            }
        }

        private static float FlatDist(Vector3 a, Vector3 b)
        {
            a.y = 0f;
            b.y = 0f;
            return Vector3.Distance(a, b);
        }
    }
}

using System;
using System.Collections.Generic;
using ContextIsles.Domain.Combat;
using ContextIsles.Domain.Dialogue;
using ContextIsles.Runtime.CameraRig;
using ContextIsles.Runtime.Characters;
using ContextIsles.Runtime.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ContextIsles.Runtime.Combat
{
    /// <summary>
    /// M1 Combat orchestrator owning pure C# TokenPool, CombatContextManager, input buffer,
    /// dialogue provider, and Boss hazard resolution; delegates player attacks/skills to CombatActionExecutor.
    /// </summary>
    public sealed class CombatEncounterController : MonoBehaviour
    {
        [Header("Scene Wiring")]
        [SerializeField] private CombatEventBus _eventBus;
        [SerializeField] private TimeScaleManager _timeScaleManager;
        [SerializeField] private ThirdPersonMover _mover;
        [SerializeField] private PartyCharacterSwitcher _switcher;
        [SerializeField] private CharacterAvatarSpawner _spawner;
        [SerializeField] private CharacterLocomotionAnimator _locomotionAnimator;
        [SerializeField] private SimpleOrbitCameraRig _cameraRig;
        [SerializeField] private BossHallucinationController _boss;

        [Header("Player Combat Tuning")]
        [SerializeField] private int _playerMaxHp = 1000;
        [SerializeField] private float _burstQCooldownSeconds = 6.0f;
        [SerializeField] private float _outOfCombatRegenPerSecond = 4.0f;

        private readonly TokenPool _tokenPool = new TokenPool();
        private readonly CombatContextManager _contextManager = new CombatContextManager();
        private readonly CombatInputBuffer _inputBuffer = new CombatInputBuffer(0.15f);
        private readonly LocalPresetDialogueProvider _dialogueProvider = new LocalPresetDialogueProvider();
        private readonly CombatOrbVisualTracker _orbTracker = new CombatOrbVisualTracker();
        private CombatActionExecutor _executor;

        private int _nextPayloadId = 1;
        private int _playerHp;
        private int _comboStep;
        private float _comboResetTimer;
        private float _attackLockRemaining;
        private float _burstQCooldownRemaining;
        private float _localAnimatorHitstopRemaining;
        private int _deepSeekChainFocusStacks;

        private bool _isHoldingE;
        private float _eHoldElapsed;
        private float _encounterElapsed;
        private int _maxSingleHit;
        private int _goldenHandoffCount;
        private int _perfectDodgeCount;

        public TokenPool TokenPool => _tokenPool;
        public CombatContextManager ContextManager => _contextManager;
        public BossHallucinationController Boss => _boss;
        public int PlayerHp => _playerHp;
        public int PlayerMaxHp => _playerMaxHp;
        public bool IsHoldingSkillE => _isHoldingE;
        public EffortTier PreviewHoldEffortTier => ComputeEffortTierFromHold(_eHoldElapsed);
        public float BurstQCooldownRemaining => _burstQCooldownRemaining;
        public int DeepSeekChainFocusStacks => _deepSeekChainFocusStacks;
        public string ActiveCharacterId => _switcher != null && _switcher.CurrentCharacter != null ? _switcher.CurrentCharacter.CharacterId : "deepseek";
        public string PartnerCharacterId => string.Equals(ActiveCharacterId, "deepseek", StringComparison.Ordinal) ? "claude" : "deepseek";

#if UNITY_EDITOR
        public void ConfigureForEditor(
            CombatEventBus eventBus,
            TimeScaleManager timeScaleManager,
            ThirdPersonMover mover,
            PartyCharacterSwitcher switcher,
            CharacterAvatarSpawner spawner,
            CharacterLocomotionAnimator locomotionAnimator,
            SimpleOrbitCameraRig cameraRig,
            BossHallucinationController boss)
        {
            _eventBus = eventBus;
            _timeScaleManager = timeScaleManager;
            _mover = mover;
            _switcher = switcher;
            _spawner = spawner;
            _locomotionAnimator = locomotionAnimator;
            _cameraRig = cameraRig;
            _boss = boss;
        }
#endif

        private void Awake()
        {
            _playerHp = _playerMaxHp;
            _executor = new CombatActionExecutor(
                this, _eventBus, _timeScaleManager, _mover, _switcher, _cameraRig, _boss, _orbTracker);
        }

        private void OnEnable()
        {
            if (_mover != null) _mover.Dodged += HandlePlayerDodged;
            if (_switcher != null) _switcher.CharacterSwitched += HandleCharacterSwitched;
            if (_boss != null)
            {
                _boss.BossAttackResolved += HandleBossAttackResolved;
                _boss.BossBroken += HandleBossBroken;
                _boss.BossDefeated += HandleBossDefeated;
            }
        }

        private void Start() => ResetEncounter();

        private void OnDisable()
        {
            if (_mover != null) _mover.Dodged -= HandlePlayerDodged;
            if (_switcher != null) _switcher.CharacterSwitched -= HandleCharacterSwitched;
            if (_boss != null)
            {
                _boss.BossAttackResolved -= HandleBossAttackResolved;
                _boss.BossBroken -= HandleBossBroken;
                _boss.BossDefeated -= HandleBossDefeated;
            }

            RestoreLocalAnimatorSpeed();
        }

        public void ResetEncounter()
        {
            _tokenPool.ResetForNewEncounter();
            _contextManager.ResetForNewEncounter();
            _dialogueProvider.ResetCooldowns();
            _inputBuffer.Clear();
            _orbTracker.ClearAll();

            _nextPayloadId = 1;
            _playerHp = _playerMaxHp;
            _comboStep = 0;
            _comboResetTimer = 0f;
            _attackLockRemaining = 0f;
            _burstQCooldownRemaining = 0f;
            _localAnimatorHitstopRemaining = 0f;
            _deepSeekChainFocusStacks = 0;
            _isHoldingE = false;
            _eHoldElapsed = 0f;
            _encounterElapsed = 0f;
            _maxSingleHit = 0;
            _goldenHandoffCount = 0;
            _perfectDodgeCount = 0;

            _timeScaleManager?.ResetAll();
            _mover?.ResetToSpawn();
            _switcher?.SwitchToIndex(0);
            _boss?.ResetEncounter();

            PublishUiState();
            _eventBus?.PublishStatusBanner("M1 战斗开始！左键普攻 · E 蓄力 · R 上下文接力 · Q 终结技");
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            _encounterElapsed += dt;

            TickLocalAnimatorHitstop(Time.unscaledDeltaTime);
            TickCooldowns(dt);
            SamplePlayerInput();
            ProcessBufferedActions();
            TickContextPayloads(dt);
            SyncBossMarkVisual();
            PublishUiState();
        }

        public int AllocatePayloadId() => _nextPayloadId++;
        public void IncrementDeepSeekChainFocus() => _deepSeekChainFocusStacks = Mathf.Min(CombatDamageCalculator.MaxChainFocusStacks, _deepSeekChainFocusStacks + 1);
        public int ConsumeDeepSeekChainFocus() { int v = _deepSeekChainFocusStacks; _deepSeekChainFocusStacks = 0; return v; }
        public void RecordGoldenHandoff() => _goldenHandoffCount++;

        public bool TriggerNormalAttack()
        {
            _comboStep = (_comboStep % 3) + 1;
            _comboResetTimer = 1.25f;
            bool hit = _executor.ExecuteNormalSwing(_comboStep, out float lockSec);
            _attackLockRemaining = lockSec;
            return hit;
        }

        public bool ExecuteSkillE(EffortTier tier) => _executor.ExecuteSkillE(tier);
        public HandoffResult ExecuteHandoffR() => _executor.ExecuteHandoffR();

        public bool ExecuteBurstQ()
        {
            if (_burstQCooldownRemaining > 0f) return false;
            if (!_executor.ExecuteBurstQ()) return false;
            _burstQCooldownRemaining = _burstQCooldownSeconds;
            return true;
        }

        public bool ResolveBossAttackForTest(int attackId, Vector3 bossPos, float radius, bool isGoldBlast)
            => ResolveBossAttack(attackId, bossPos, radius, isGoldBlast);

        public bool ApplyBossDamage(int damage, float toughnessDamage, bool interruptGold, DamagePopKind kind, Vector3? popPos = null)
        {
            if (_boss == null) return false;
            if (damage > _maxSingleHit) _maxSingleHit = damage;
            Vector3 pos = popPos ?? (_boss.transform.position + Vector3.up * 2.2f);
            _eventBus?.PublishDamagePop(pos, damage, kind);
            return _boss.ApplyDamage(damage, toughnessDamage, interruptGold);
        }

        public void NotifyLowToken()
        {
            _eventBus?.PublishStatusBanner("Token 不足！普攻或极限闪避回复");
            TryPublishDialogue(DialogueTrigger.LowToken);
        }

        public void TryPublishDialogue(DialogueTrigger trigger)
        {
            DialogueLine line = _dialogueProvider.TryProduceLine(trigger, BuildDialogueContext(), Time.unscaledTimeAsDouble);
            if (line != null) _eventBus?.PublishDialogueLine(line);
        }

        public void TriggerLocalHitstop(float unscaledSeconds)
        {
            _localAnimatorHitstopRemaining = Mathf.Max(_localAnimatorHitstopRemaining, unscaledSeconds);
            if (_locomotionAnimator != null && _locomotionAnimator.BoundAnimator != null)
            {
                _locomotionAnimator.BoundAnimator.speed = 0f;
            }

            _boss?.PauseVisualForHitstop(unscaledSeconds);
        }

        public ContextPayload FindActiveTargetMark()
        {
            IReadOnlyList<ContextPayload> active = _contextManager.ActivePayloads;
            for (int i = active.Count - 1; i >= 0; i--)
            {
                if (active[i].IsActive && active[i].Type == PayloadType.TargetMark) return active[i];
            }

            return null;
        }

        private void TickLocalAnimatorHitstop(float unscaledDt)
        {
            if (_localAnimatorHitstopRemaining <= 0f) return;
            _localAnimatorHitstopRemaining = Mathf.Max(0f, _localAnimatorHitstopRemaining - unscaledDt);
            if (_localAnimatorHitstopRemaining <= 0f) RestoreLocalAnimatorSpeed();
        }

        private void TickCooldowns(float dt)
        {
            if (_burstQCooldownRemaining > 0f) _burstQCooldownRemaining = Mathf.Max(0f, _burstQCooldownRemaining - dt);
            if (_comboResetTimer > 0f && (_comboResetTimer -= dt) <= 0f) _comboStep = 0;
            if (_attackLockRemaining > 0f && (_attackLockRemaining -= dt) <= 0f) _mover?.SetAttackMovementPaused(false);
            if (_boss != null && _boss.IsDefeated) _tokenPool.RegenerateOutOfCombat(dt, _outOfCombatRegenPerSecond);
        }

        private void SamplePlayerInput()
        {
            Keyboard kb = Keyboard.current;
            Mouse mouse = Mouse.current;
            float now = Time.unscaledTime;

            if (kb != null && kb.f5Key.wasPressedThisFrame) { ResetEncounter(); return; }
            if (kb != null && kb.f8Key.wasPressedThisFrame && _boss != null)
            {
                _eventBus?.PublishStatusBanner($"Boss 金光前摇切换为 {_boss.ToggleGoldTelegraphDuration():F1}s 对照模式");
            }

            if (kb != null && kb.f9Key.wasPressedThisFrame && _cameraRig != null)
            {
                _cameraRig.ScreenShakeEnabled = !_cameraRig.ScreenShakeEnabled;
                _eventBus?.PublishStatusBanner(_cameraRig.ScreenShakeEnabled ? "镜头震动：开启" : "镜头震动：关闭");
            }

            if (mouse != null && mouse.leftButton.wasPressedThisFrame) _inputBuffer.Push(BufferedCombatAction.NormalAttack, now);
            if (kb != null && kb.rKey.wasPressedThisFrame) _inputBuffer.Push(BufferedCombatAction.HandoffR, now);
            if (kb != null && kb.qKey.wasPressedThisFrame) _inputBuffer.Push(BufferedCombatAction.BurstQ, now);

            if (kb != null)
            {
                if (kb.eKey.wasPressedThisFrame) { _isHoldingE = true; _eHoldElapsed = 0f; }
                else if (_isHoldingE && kb.eKey.isPressed) { _eHoldElapsed += Time.deltaTime; }
                else if (_isHoldingE && kb.eKey.wasReleasedThisFrame)
                {
                    EffortTier tier = ComputeEffortTierFromHold(_eHoldElapsed);
                    _isHoldingE = false;
                    _eHoldElapsed = 0f;
                    ExecuteSkillE(tier);
                }
            }
        }

        private void ProcessBufferedActions()
        {
            float now = Time.unscaledTime;
            if (_inputBuffer.ConsumeIfBuffered(BufferedCombatAction.HandoffR, now)) ExecuteHandoffR();
            if (_inputBuffer.ConsumeIfBuffered(BufferedCombatAction.BurstQ, now)) ExecuteBurstQ();
            if (_attackLockRemaining <= 0f && (_mover == null || !_mover.IsDodging)
                && _inputBuffer.ConsumeIfBuffered(BufferedCombatAction.NormalAttack, now))
            {
                TriggerNormalAttack();
            }
        }

        private void TickContextPayloads(float dt)
        {
            List<ContextPayload> expired = _contextManager.Tick(dt);
            for (int i = 0; i < expired.Count; i++)
            {
                if (expired[i].Type == PayloadType.ChargeOrb) _executor.HandleNaturalOrbDetonation(expired[i]);
            }
        }

        private void HandleBossAttackResolved(int attackId, Vector3 bossPos, float radius, bool isGoldBlast)
            => ResolveBossAttack(attackId, bossPos, radius, isGoldBlast);

        private bool ResolveBossAttack(int attackId, Vector3 bossPos, float radius, bool isGoldBlast)
        {
            if (_mover == null) return false;
            Vector3 playerPos = _mover.transform.position;
            if (Vector3.Distance(new Vector3(bossPos.x, 0f, bossPos.z), new Vector3(playerPos.x, 0f, playerPos.z)) > radius) return false;

            if (isGoldBlast && IsBlockedByCoverPillar(bossPos, playerPos))
            {
                _eventBus?.PublishStatusBanner("掩体成功挡下金光冲击！");
                return false;
            }

            if (_mover.IsInPerfectDodgeWindow)
            {
                if (_tokenPool.TryGainFromPerfectDodge(attackId))
                {
                    _perfectDodgeCount++;
                    _timeScaleManager?.TriggerPerfectDodgeSlowMo(0.25f, 0.38f);
                    CombatVfxPrimitives.SpawnExpandingRing(playerPos + Vector3.up, new Color(0.25f, 0.95f, 1.0f, 1f), 0.4f, 4.0f, 0.30f);
                    _eventBus?.PublishPerfectDodge(CombatBalanceDefaults.PerfectDodgeTokenGain);
                    _eventBus?.PublishStatusBanner("极限闪避！子弹时间 +25 Token");
                    TryPublishDialogue(DialogueTrigger.PerfectDodge);
                }

                return false;
            }

            if (_mover.IsInvulnerable) return false;

            int dmg = isGoldBlast ? 260 : 140;
            _playerHp = Mathf.Max(0, _playerHp - dmg);
            _eventBus?.PublishDamagePop(playerPos + Vector3.up * 1.6f, dmg, DamagePopKind.PlayerHit);
            _cameraRig?.TriggerShake(0.22f, 0.18f);

            if (_playerHp <= 0)
            {
                _eventBus?.PublishEncounterEnded(false, BuildDialogueContext());
                _playerHp = _playerMaxHp;
                _eventBus?.PublishStatusBanner("生命归零，自动复活继续练招（按 F5 完整重置）");
            }

            return true;
        }

        private static bool IsBlockedByCoverPillar(Vector3 bossPos, Vector3 playerPos)
        {
            Vector3 origin = bossPos + Vector3.up * 1.2f;
            Vector3 delta = (playerPos + Vector3.up * 1.1f) - origin;
            float dist = delta.magnitude;
            if (dist < 0.1f) return false;
            RaycastHit[] hits = Physics.RaycastAll(origin, delta / dist, dist, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < hits.Length; i++)
            {
                if (hits[i].collider != null && hits[i].collider.name.StartsWith("CoverPillar", StringComparison.Ordinal)) return true;
            }

            return false;
        }

        private void HandlePlayerDodged() { _isHoldingE = false; _eHoldElapsed = 0f; _attackLockRemaining = 0f; }
        private void HandleCharacterSwitched(int _, CharacterBaseSO c)
        {
            if (c != null && string.Equals(c.CharacterId, "claude", StringComparison.Ordinal)) _deepSeekChainFocusStacks = 0;
            TryPublishDialogue(DialogueTrigger.CharacterSwitch);
        }

        private void HandleBossBroken() => TryPublishDialogue(DialogueTrigger.BossBreak);

        private void HandleBossDefeated()
        {
            _contextManager.NotifyEntityDied(BossHallucinationController.BossEntityId);
            TryPublishDialogue(DialogueTrigger.BossDefeated);
            _eventBus?.PublishEncounterEnded(true, BuildDialogueContext());
        }

        private DialogueContext BuildDialogueContext() => new DialogueContext
        {
            ActiveCharacterId = ActiveCharacterId,
            ExecutorCharacterId = ActiveCharacterId,
            MaxSingleHit = _maxSingleHit,
            GoldenHandoffCount = _goldenHandoffCount,
            PerfectDodgeCount = _perfectDodgeCount,
            ClearSeconds = _encounterElapsed
        };

        private void RestoreLocalAnimatorSpeed()
        {
            if (_locomotionAnimator != null && _locomotionAnimator.BoundAnimator != null)
            {
                _locomotionAnimator.BoundAnimator.speed = 1f;
            }
        }

        private void SyncBossMarkVisual()
        {
            if (_boss == null) return;
            ContextPayload mark = FindActiveTargetMark();
            _boss.UpdateMarkVisual(mark != null ? mark.RecordedHits : 0);
        }

        private void PublishUiState()
        {
            if (_eventBus == null) return;
            _eventBus.PublishTokenChanged(_tokenPool.Current, _tokenPool.Max);
            _eventBus.PublishEligiblePayloadChanged(_contextManager.GetEligiblePayload());
        }

        private static EffortTier ComputeEffortTierFromHold(float holdSeconds)
        {
            if (holdSeconds >= 0.95f) return EffortTier.High;
            if (holdSeconds >= 0.35f) return EffortTier.Medium;
            return EffortTier.Low;
        }
    }
}

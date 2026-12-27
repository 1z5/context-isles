using System;
using System.Collections.Generic;
using ContextIsles.Domain.Combat;
using ContextIsles.Domain.Dialogue;
using ContextIsles.Runtime.CameraRig;
using ContextIsles.Runtime.Characters;
using ContextIsles.Runtime.Core;
using UnityEngine;

namespace ContextIsles.Runtime.Combat
{
    /// <summary>
    /// M1 combat orchestrator: owns the pure C# TokenPool / CombatContextManager / dialogue provider, ticks
    /// cooldowns and payloads, and routes input to <see cref="CombatActionExecutor"/> (player actions),
    /// <see cref="CombatHandoffExecutor"/> (R handoff),
    /// <see cref="CombatInputSampler"/> (unscaled input) and <see cref="PlayerHazardResolver"/> (Boss hazards).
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
        private CombatHandoffExecutor _handoff;
        private CombatInputSampler _input;
        private PlayerHazardResolver _hazards;

        private int _nextPayloadId = 1;
        private int _comboStep;
        private float _comboResetTimer;
        private float _attackLockRemaining;
        private float _movementLockRemaining;
        private float _burstQCooldownRemaining;
        private float _localAnimatorHitstopRemaining;
        private int _deepSeekChainFocusStacks;
        private float _encounterElapsed;
        private int _maxSingleHit;
        private int _goldenHandoffCount;
        private bool _suppressBreakDialogue;
        private bool _isHandoffSwapping;

        public TokenPool TokenPool => _tokenPool;
        public CombatContextManager ContextManager => _contextManager;
        public BossHallucinationController Boss => _boss;
        public int PlayerHp => _hazards != null ? _hazards.CurrentHp : _playerMaxHp;
        public int PlayerMaxHp => _playerMaxHp;
        public bool IsHoldingSkillE => _input != null && _input.IsHoldingSkill;
        public EffortTier PreviewHoldEffortTier => _input != null ? _input.PreviewTier : EffortTier.Low;
        public float BurstQCooldownRemaining => _burstQCooldownRemaining;
        public int DeepSeekChainFocusStacks => _deepSeekChainFocusStacks;
        public bool HasPendingNormalStrike => _executor != null && _executor.HasPendingNormalStrike;
        public bool LastNormalStrikeHit => _executor != null && _executor.LastNormalStrikeHit;

        public string ActiveCharacterId =>
            _switcher != null && _switcher.CurrentCharacter != null ? _switcher.CurrentCharacter.CharacterId : CharacterIds.DeepSeek;

        public string PartnerCharacterId =>
            string.Equals(ActiveCharacterId, CharacterIds.DeepSeek, StringComparison.Ordinal) ? CharacterIds.Claude : CharacterIds.DeepSeek;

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
            _input = new CombatInputSampler(_inputBuffer);
            _hazards = new PlayerHazardResolver(_playerMaxHp, _mover, _tokenPool, _timeScaleManager, _eventBus, _cameraRig);
            _hazards.PerfectDodged += HandlePerfectDodged;
            _hazards.PlayerDowned += HandlePlayerDowned;
            _executor = new CombatActionExecutor(
                this, _eventBus, _timeScaleManager, _mover, _cameraRig, _boss, _orbTracker, _locomotionAnimator);
            _handoff = new CombatHandoffExecutor(
                this, _eventBus, _timeScaleManager, _mover, _cameraRig, _boss, _orbTracker, _locomotionAnimator);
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
            _tokenPool.ResetToBaseline();
            _contextManager.ResetForNewEncounter();
            _dialogueProvider.ResetCooldowns();
            _inputBuffer.Clear();
            _input.CancelHold();
            _executor.CancelPendingStrike();
            _orbTracker.ClearAll();
            _hazards.Reset();

            _nextPayloadId = 1;
            _comboStep = 0;
            _comboResetTimer = 0f;
            _attackLockRemaining = 0f;
            _movementLockRemaining = 0f;
            _burstQCooldownRemaining = 0f;
            RestoreLocalAnimatorSpeed();
            _localAnimatorHitstopRemaining = 0f;
            _deepSeekChainFocusStacks = 0;
            _encounterElapsed = 0f;
            _maxSingleHit = 0;
            _goldenHandoffCount = 0;
            _suppressBreakDialogue = false;
            _isHandoffSwapping = false;

            if (_timeScaleManager != null) _timeScaleManager.ResetAll();
            if (_mover != null) _mover.ResetToSpawn();
            if (_switcher != null) PerformHandoffCharacterSwap(0);
            if (_boss != null) _boss.ResetEncounter();

            PublishUiState();
            Banner("M1 战斗开始！左键普攻 · E 蓄力 · R 上下文接力 · Q 终结技");
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            _encounterElapsed += dt;

            TickLocalAnimatorHitstop(Time.unscaledDeltaTime);
            TickCooldowns(dt);

            bool relockOnClick = _cameraRig != null && _cameraRig.RequiresClickToRelock;
            CombatInputFrame frame = _input.Sample(Time.unscaledTime, Time.unscaledDeltaTime, relockOnClick);
            if (frame.CursorRelockRequested && _cameraRig != null) _cameraRig.LockCursor();
            if (HandleMetaInput(frame)) return;

            // Settle already-active payload expirations BEFORE processing same-frame R handoffs (docs/01 §五).
            TickContextPayloads(dt);
            _executor.Tick(dt);
            if (frame.SkillReleased) ExecuteSkillE(frame.SkillTier);

            ProcessBufferedActions();
            SyncBossMarkVisual();
            PublishUiState();
        }

        public int AllocatePayloadId() => _nextPayloadId++;
        public void IncrementDeepSeekChainFocus() => _deepSeekChainFocusStacks = Mathf.Min(CombatDamageCalculator.MaxChainFocusStacks, _deepSeekChainFocusStacks + 1);
        public int ConsumeDeepSeekChainFocus() { int v = _deepSeekChainFocusStacks; _deepSeekChainFocusStacks = 0; return v; }
        public void RecordGoldenHandoff() => _goldenHandoffCount++;

        public void LockMovementBriefly(float seconds)
        {
            if (seconds <= 0f || _mover == null) return;
            _movementLockRemaining = Mathf.Max(_movementLockRemaining, seconds);
            _mover.SetAttackMovementPaused(true);
        }

        public void CancelPendingActionsForHandoff()
        {
            _input.CancelHold();
            _executor.CancelPendingStrike();
            _attackLockRemaining = 0f;
        }

        public void PerformHandoffCharacterSwap(int targetIndex)
        {
            if (_switcher == null) return;
            _isHandoffSwapping = true;
            try
            {
                _switcher.SwitchToIndex(targetIndex);
            }
            finally
            {
                _isHandoffSwapping = false;
            }
        }

        public bool TryGrantHomingBarrageTokenRefund(int payloadId, int missileCount)
        {
            int refund = CombatDamageCalculator.ComputeHomingBarrageTokenRefund(missileCount);
            if (!_tokenPool.TryGainFromOrbRefund(payloadId, hitValidEnemy: true, refundAmount: refund)) return false;
            Banner($"升维追踪命中回蓝 +{refund} Token");
            return true;
        }

        public bool TriggerNormalAttack()
        {
            _comboStep = (_comboStep % 3) + 1;
            _comboResetTimer = 1.25f;
            if (!_executor.ExecuteNormalSwing(_comboStep, out float lockSec, out float moveLockSec)) return false;
            _attackLockRemaining = lockSec;
            LockMovementBriefly(moveLockSec);
            return true;
        }

        public bool ExecuteSkillE(EffortTier tier) => _executor.ExecuteSkillE(tier);
        public HandoffResult ExecuteHandoffR() => _handoff.Execute();

        public bool ExecuteBurstQ()
        {
            _input.CancelHold();
            if (_burstQCooldownRemaining > 0f || !_executor.ExecuteBurstQ()) return false;
            _burstQCooldownRemaining = _burstQCooldownSeconds;
            return true;
        }

        public bool ResolveBossAttackForTest(int attackId, Vector3 bossPos, float radius, bool isGoldBlast)
            => _hazards.Resolve(attackId, bossPos, radius, isGoldBlast);

        public bool ApplyBossDamage(
            int damage,
            float toughnessDamage,
            bool interruptGold,
            DamagePopKind kind,
            Vector3? popPos = null,
            bool suppressBreakDialogue = false)
        {
            if (_boss == null) return false;
            if (damage > _maxSingleHit) _maxSingleHit = damage;
            float jitterX = ((_nextPayloadId + damage) % 5 - 2) * 0.28f;
            Vector3 pos = popPos ?? (_boss.transform.position + new Vector3(jitterX, 2.55f, 0f));
            if (_eventBus != null) _eventBus.PublishDamagePop(pos, damage, kind);

            bool prevSuppress = _suppressBreakDialogue;
            _suppressBreakDialogue = suppressBreakDialogue;
            try
            {
                return _boss.ApplyDamage(damage, toughnessDamage, interruptGold);
            }
            finally
            {
                _suppressBreakDialogue = prevSuppress;
            }
        }

        public void NotifyLowToken()
        {
            Banner("Token 不足！普攻或极限闪避回复");
            TryPublishDialogue(DialogueTrigger.LowToken);
        }

        public void TryPublishDialogue(DialogueTrigger trigger)
        {
            DialogueLine line = _dialogueProvider.TryProduceLine(trigger, BuildDialogueContext(), Time.unscaledTimeAsDouble);
            if (line != null && _eventBus != null) _eventBus.PublishDialogueLine(line);
        }

        public void TriggerLocalHitstop(float unscaledSeconds)
        {
            _localAnimatorHitstopRemaining = Mathf.Max(_localAnimatorHitstopRemaining, unscaledSeconds);
            if (_locomotionAnimator != null && _locomotionAnimator.BoundAnimator != null) _locomotionAnimator.BoundAnimator.speed = 0f;
            if (_boss != null) _boss.PauseVisualForHitstop(unscaledSeconds);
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

        private bool HandleMetaInput(in CombatInputFrame frame)
        {
            if (frame.ResetRequested)
            {
                ResetEncounter();
                return true;
            }

            if (frame.ToggleGoldDurationRequested && _boss != null)
            {
                Banner($"Boss 金光前摇切换为 {_boss.ToggleGoldTelegraphDuration():F1}s 对照模式");
            }

            if (frame.ToggleScreenShakeRequested && _cameraRig != null)
            {
                _cameraRig.ScreenShakeEnabled = !_cameraRig.ScreenShakeEnabled;
                Banner(_cameraRig.ScreenShakeEnabled ? "镜头震动：开启" : "镜头震动：关闭");
            }

            return false;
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
            if (_attackLockRemaining > 0f) _attackLockRemaining = Mathf.Max(0f, _attackLockRemaining - dt);
            if (_movementLockRemaining > 0f && (_movementLockRemaining -= dt) <= 0f && _mover != null) _mover.SetAttackMovementPaused(false);
            if (_boss != null && _boss.IsDefeated) _tokenPool.RegenerateOutOfCombat(dt, _outOfCombatRegenPerSecond);
        }

        private void ProcessBufferedActions()
        {
            float now = Time.unscaledTime;
            if (_inputBuffer.ConsumeIfBuffered(BufferedCombatAction.HandoffR, now)) ExecuteHandoffR();
            if (_inputBuffer.ConsumeIfBuffered(BufferedCombatAction.BurstQ, now)) ExecuteBurstQ();
            bool canAttack = !_input.IsHoldingSkill && _attackLockRemaining <= 0f && (_mover == null || !_mover.IsDodging);
            if (canAttack && _inputBuffer.ConsumeIfBuffered(BufferedCombatAction.NormalAttack, now)) TriggerNormalAttack();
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
            => _hazards.Resolve(attackId, bossPos, radius, isGoldBlast);

        private void HandlePlayerDodged()
        {
            _input.CancelHold();
            _executor.CancelPendingStrike();
            RestoreLocalAnimatorSpeed();
            _localAnimatorHitstopRemaining = 0f;
            _attackLockRemaining = 0f;
            _movementLockRemaining = 0f;
        }

        private void HandleCharacterSwitched(int _, CharacterBaseSO character)
        {
            _input.CancelHold();
            _executor.CancelPendingStrike();
            _attackLockRemaining = 0f;
            _movementLockRemaining = 0f;
            if (_mover != null) _mover.SetAttackMovementPaused(false);

            if (character != null && string.Equals(character.CharacterId, CharacterIds.Claude, StringComparison.Ordinal))
            {
                _deepSeekChainFocusStacks = 0;
            }

            if (!_isHandoffSwapping) TryPublishDialogue(DialogueTrigger.CharacterSwitch);
        }

        private void HandleBossBroken()
        {
            if (!_suppressBreakDialogue) TryPublishDialogue(DialogueTrigger.BossBreak);
        }
        private void HandlePerfectDodged() => TryPublishDialogue(DialogueTrigger.PerfectDodge);

        private void HandlePlayerDowned()
        {
            if (_eventBus != null) _eventBus.PublishEncounterEnded(false, BuildDialogueContext());
        }

        private void HandleBossDefeated()
        {
            _contextManager.NotifyEntityDied(BossHallucinationController.BossEntityId);
            TryPublishDialogue(DialogueTrigger.BossDefeated);
            if (_eventBus != null) _eventBus.PublishEncounterEnded(true, BuildDialogueContext());
        }

        private DialogueContext BuildDialogueContext() => new DialogueContext
        {
            ActiveCharacterId = ActiveCharacterId,
            ExecutorCharacterId = ActiveCharacterId,
            MaxSingleHit = _maxSingleHit,
            GoldenHandoffCount = _goldenHandoffCount,
            PerfectDodgeCount = _hazards != null ? _hazards.PerfectDodgeCount : 0,
            ClearSeconds = _encounterElapsed
        };

        private void RestoreLocalAnimatorSpeed()
        {
            if (_locomotionAnimator != null && _locomotionAnimator.BoundAnimator != null) _locomotionAnimator.BoundAnimator.speed = 1f;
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

        private void Banner(string text)
        {
            if (_eventBus != null) _eventBus.PublishStatusBanner(text);
        }
    }
}

using System;
using System.Collections.Generic;
using ContextIsles.Domain.Combat;
using ContextIsles.Domain.Dialogue;
using ContextIsles.Domain.Progression;
using ContextIsles.Runtime.CameraRig;
using ContextIsles.Runtime.Characters;
using ContextIsles.Runtime.Cinematics;
using ContextIsles.Runtime.Core;
using UnityEngine;

namespace ContextIsles.Runtime.Combat
{
    /// <summary>
    /// M1/M2 combat orchestrator working against <see cref="CombatTargetRegistry"/> (<see cref="ICombatTarget"/>).
    /// Owns TokenPool / CombatContextManager / PromptModStack and delegates execution to focused sub-components:
    /// <see cref="CombatActionExecutor"/>, <see cref="CombatHandoffExecutor"/>, <see cref="CombatModEffectRunner"/>,
    /// <see cref="CombatInputSampler"/>, and <see cref="PlayerHazardResolver"/>.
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
        [SerializeField] private BurstCinematicDirector _burstCinematic;
        [SerializeField] private StylizedVisualLibrarySO _visualLibrary;
        [SerializeField] private bool _sandboxAutoResetOnStart = true;

        [Header("Player Combat Tuning")]
        [SerializeField] private int _playerMaxHp = 1000;
        [SerializeField] private float _burstQCooldownSeconds = 6.0f;
        [SerializeField] private float _outOfCombatRegenPerSecond = 4.0f;

        private readonly TokenPool _tokenPool = new TokenPool();
        private readonly CombatContextManager _contextManager = new CombatContextManager();
        private readonly CombatInputBuffer _inputBuffer = new CombatInputBuffer(0.15f);
        private readonly LocalPresetDialogueProvider _dialogueProvider = new LocalPresetDialogueProvider();
        private readonly CombatOrbVisualTracker _orbTracker = new CombatOrbVisualTracker();
        private readonly CombatTargetRegistry _targets = new CombatTargetRegistry();
        private PromptModStack _mods = new PromptModStack();

        private CombatActionExecutor _executor;
        private CombatHandoffExecutor _handoff;
        private CombatModEffectRunner _modRunner;
        private CombatInputSampler _input;
        private PlayerHazardResolver _hazards;
        private ExperimentalCombatLab _lab;
        private CharacterWeaponRig _weaponRig;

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
        private int _goldInterruptCount;
        private int _totalHandoffCount;
        private bool _suppressBreakDialogue;
        private bool _isHandoffSwapping;
        private bool _inputPausedForUi;
        private bool _combatInputEnabled = true;
        private bool _applyingOverflowDamage;

        public TokenPool TokenPool => _tokenPool;
        public CombatContextManager ContextManager => _contextManager;
        public CombatTargetRegistry Targets => _targets;
        public PromptModStack Mods => _mods;
        public BossHallucinationController Boss => _boss;
        public int PlayerHp => _hazards != null ? _hazards.CurrentHp : _playerMaxHp;
        public int PlayerMaxHp => _playerMaxHp;
        public bool IsHoldingSkillE => _input != null && _input.IsHoldingSkill;
        public EffortTier PreviewHoldEffortTier => _input != null ? _input.PreviewTier : EffortTier.Low;
        public float BurstQCooldownRemaining => _burstQCooldownRemaining;
        public int DeepSeekChainFocusStacks => _deepSeekChainFocusStacks;
        public bool HasPendingNormalStrike => _executor != null && _executor.HasPendingNormalStrike;
        public bool LastNormalStrikeHit => _executor != null && _executor.LastNormalStrikeHit;
        public bool IsInputPausedForUi => _inputPausedForUi;
        public bool IsCombatInputEnabled => _combatInputEnabled;
        public BurstCinematicDirector BurstCinematic => _burstCinematic;
        public ExperimentalCombatLab Lab => _lab;
        public CharacterWeaponRig WeaponRig => _weaponRig;

        public string ActiveCharacterId =>
            _switcher != null && _switcher.CurrentCharacter != null ? _switcher.CurrentCharacter.CharacterId : CharacterIds.DeepSeek;

        public string PartnerCharacterId =>
            string.Equals(ActiveCharacterId, CharacterIds.DeepSeek, StringComparison.Ordinal) ? CharacterIds.Claude : CharacterIds.DeepSeek;

        public event Action<int> DamageDealt;
        public event Action GoldenHandoffRecorded;
        public event Action<HandoffResult> HandoffRecorded;
        public event Action<string> ModTriggered;
        public event Action PerfectDodgeRecorded;
        public event Action PlayerDownedEvent;

#if UNITY_EDITOR
        public void ConfigureForEditor(
            CombatEventBus eventBus,
            TimeScaleManager timeScaleManager,
            ThirdPersonMover mover,
            PartyCharacterSwitcher switcher,
            CharacterAvatarSpawner spawner,
            CharacterLocomotionAnimator locomotionAnimator,
            SimpleOrbitCameraRig cameraRig,
            BossHallucinationController boss,
            bool sandboxAutoResetOnStart = true,
            BurstCinematicDirector burstCinematic = null,
            StylizedVisualLibrarySO visualLibrary = null)
        {
            _eventBus = eventBus;
            _timeScaleManager = timeScaleManager;
            _mover = mover;
            _switcher = switcher;
            _spawner = spawner;
            _locomotionAnimator = locomotionAnimator;
            _cameraRig = cameraRig;
            _boss = boss;
            _sandboxAutoResetOnStart = sandboxAutoResetOnStart;
            _burstCinematic = burstCinematic;
            if (visualLibrary != null) _visualLibrary = visualLibrary;
        }
#endif

        public void BindPromptMods(PromptModStack externalMods) => _mods = externalMods ?? new PromptModStack();

        public void SetAutoReviveOnZeroHp(bool autoRevive)
        {
            if (_hazards != null) _hazards.AutoReviveOnZeroHp = autoRevive;
        }

        public void SetCombatInputEnabled(bool enabled)
        {
            _combatInputEnabled = enabled;
            bool cinematicPlaying = _burstCinematic != null && _burstCinematic.IsPlaying;
            if (_switcher != null) _switcher.SetInputPaused(!enabled || _inputPausedForUi || cinematicPlaying);
            if (!enabled)
            {
                _inputBuffer.Clear();
                if (_input != null) _input.CancelHold();
                if (_executor != null) _executor.CancelPendingStrike();
                _comboStep = 0;
                _comboResetTimer = 0f;
                _attackLockRemaining = 0f;
                _movementLockRemaining = 0f;
                RestoreLocalAnimatorSpeed();
                _localAnimatorHitstopRemaining = 0f;
                if (_cameraRig != null) _cameraRig.SetLockOnCandidate(null);
            }
        }

        public void SetInputPausedForUi(bool paused)
        {
            _inputPausedForUi = paused;
            bool cinematicPlaying = _burstCinematic != null && _burstCinematic.IsPlaying;
            if (_switcher != null) _switcher.SetInputPaused(paused || !_combatInputEnabled || cinematicPlaying);
            if (_mover != null)
            {
                _mover.SetUiInputPaused(paused);
                _mover.SetAttackMovementPaused(paused);
            }

            if (_boss != null) _boss.SetUiPaused(paused);
            if (_cameraRig != null) _cameraRig.IsUiPaused = paused;
            if (paused)
            {
                _inputBuffer.Clear();
                if (_input != null) _input.CancelHold();
                if (_executor != null) _executor.CancelPendingStrike();
            }
        }

        public ICombatTarget GetPrimaryTarget()
        {
            if (_mover == null) return _boss;
            float maxRange = _sandboxAutoResetOnStart ? 60f : 28f;
            float maxVertical = _sandboxAutoResetOnStart ? 8f : 4.5f;
            return _targets.FindPrimaryTarget(_mover.transform.position, maxRange, null, maxVertical);
        }

        private void Awake()
        {
            if (_visualLibrary != null) StylizedVisualLibrarySO.Active = _visualLibrary;
            _input = new CombatInputSampler(_inputBuffer);
            _hazards = new PlayerHazardResolver(_playerMaxHp, _mover, _tokenPool, _timeScaleManager, _eventBus, _cameraRig);
            _hazards.PerfectDodged += HandlePerfectDodged;
            _hazards.PlayerDowned += HandlePlayerDowned;
            if (_spawner != null)
            {
                _weaponRig = _spawner.GetComponent<CharacterWeaponRig>();
                if (_weaponRig == null) _weaponRig = _spawner.gameObject.AddComponent<CharacterWeaponRig>();
            }
            _executor = new CombatActionExecutor(
                this, _eventBus, _timeScaleManager, _mover, _cameraRig, _orbTracker, _locomotionAnimator, _weaponRig);
            _handoff = new CombatHandoffExecutor(
                this, _eventBus, _timeScaleManager, _mover, _cameraRig, _orbTracker, _locomotionAnimator, _weaponRig);
            _modRunner = new CombatModEffectRunner(this, _orbTracker);
            _lab = new ExperimentalCombatLab(this, _timeScaleManager, _cameraRig, _eventBus);
            if (_boss != null) _targets.Register(_boss);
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

        private void Start()
        {
            if (_sandboxAutoResetOnStart) ResetEncounter();
            else SoftResetCombatState();
        }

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
            if (_burstCinematic != null) _burstCinematic.CancelImmediate();
        }

        public void SoftResetCombatState()
        {
            if (_burstCinematic != null) _burstCinematic.CancelImmediate();
            if (_hazards != null) _hazards.IsCinematicInvulnerable = false;
            _tokenPool.ResetToBaseline();
            _contextManager.ResetForNewEncounter();
            _dialogueProvider.ResetCooldowns();
            _inputBuffer.Clear();
            _input.CancelHold();
            _executor.CancelPendingStrike();
            _executor.ResetEncounterHints();
            _modRunner.Clear();
            _orbTracker.ClearAll();
            _hazards.Reset();
            if (_lab != null) _lab.ResetEncounterState();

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
            _goldInterruptCount = 0;
            _totalHandoffCount = 0;
            _suppressBreakDialogue = false;
            _isHandoffSwapping = false;
            _applyingOverflowDamage = false;

            if (_timeScaleManager != null) _timeScaleManager.ResetAll();
            PublishUiState();
        }

        public void ResetEncounter()
        {
            SoftResetCombatState();
            if (_mover != null) _mover.ResetToSpawn();
            if (_switcher != null) PerformHandoffCharacterSwap(0);
            if (_boss != null) _boss.ResetEncounter();
            Banner("M1 战斗开始！左键普攻 · E 蓄力 · R 上下文接力 · Q 终结技");
        }

        private void Update()
        {
            TickLocalAnimatorHitstop(Time.unscaledDeltaTime);
            bool cinematicPlaying = _burstCinematic != null && _burstCinematic.IsPlaying;
            if (_hazards != null) _hazards.IsCinematicInvulnerable = cinematicPlaying;
            if (_switcher != null) _switcher.SetInputPaused(!_combatInputEnabled || _inputPausedForUi || cinematicPlaying);

            if (!_combatInputEnabled)
            {
                return;
            }

            if (_inputPausedForUi)
            {
                PublishUiState();
                return;
            }

            float dt = Time.deltaTime;
            _encounterElapsed += dt;
            TickCooldowns(dt);

            if (_cameraRig != null)
            {
                ICombatTarget primary = GetPrimaryTarget();
                _cameraRig.SetLockOnCandidate(primary != null ? primary.TargetTransform : null);
            }

            bool relockOnClick = _cameraRig != null && _cameraRig.RequiresClickToRelock;
            CombatInputFrame frame = _input.Sample(Time.unscaledTime, Time.unscaledDeltaTime, relockOnClick);
            if (frame.CursorRelockRequested && _cameraRig != null) _cameraRig.LockCursor();
            if (HandleMetaInput(frame)) return;

            TickContextPayloads(dt);
            _executor.Tick(dt);
            _modRunner.Tick(dt);
            if (_lab != null)
            {
                bool deepHolding = IsHoldingSkillE && string.Equals(ActiveCharacterId, CharacterIds.DeepSeek, StringComparison.Ordinal);
                _lab.Tick(dt, deepHolding, cinematicPlaying);
            }
            if (!cinematicPlaying && frame.SkillReleased) ExecuteSkillE(frame.SkillTier);

            ProcessBufferedActions(cinematicPlaying);
            SyncTargetMarkVisuals();
            PublishUiState();
        }

        public int GetCollapsibleFieldZoneTargetCount(ContextPayload payload)
            => _handoff != null ? _handoff.CountCollapsibleFieldZoneTargets(payload, out _, out _) : 0;

        public int AllocatePayloadId() => _nextPayloadId++;
        public void IncrementDeepSeekChainFocus() => _deepSeekChainFocusStacks = Mathf.Min(_mods.MaxChainFocusStacks, _deepSeekChainFocusStacks + 1);
        public int ConsumeDeepSeekChainFocus() { int v = _deepSeekChainFocusStacks; _deepSeekChainFocusStacks = 0; return v; }
        public void RecordGoldenHandoff() { _goldenHandoffCount++; GoldenHandoffRecorded?.Invoke(); }
        public void RecordHandoffExecuted(HandoffResult result)
        {
            if (result == null || !result.Succeeded) return;
            _totalHandoffCount++;
            if (result.InterruptedBoss) _goldInterruptCount++;
            HandoffRecorded?.Invoke(result);
        }

        public void RecordModTriggered(string modId)
        {
            if (!string.IsNullOrEmpty(modId) && _mods.HasMod(modId)) ModTriggered?.Invoke(modId);
        }

        public int TryConsumeClaudeOverflowBurst(ICombatTarget target)
        {
            if (_lab == null || _applyingOverflowDamage) return 0;
            _applyingOverflowDamage = true;
            try { return _lab.TryConsumeClaudeOverflowBurst(target); }
            finally { _applyingOverflowDamage = false; }
        }
        public void ScheduleEchoRefactorBlades(ICombatTarget target, int baseDamage) => _modRunner.ScheduleEchoRefactorBlades(target, baseDamage);

        public void TriggerBurstCinematic(string characterId, Vector3 targetPos)
        {
            if (_burstCinematic == null || _mover == null) return;
            _burstCinematic.PlayBurst(characterId, _mover.transform, targetPos);
            if (_hazards != null) _hazards.IsCinematicInvulnerable = _burstCinematic.IsPlaying;
        }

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
            try { _switcher.SwitchToIndex(targetIndex); }
            finally { _isHandoffSwapping = false; }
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

        public bool ResolveEnemyHazard(int attackId, Vector3 attackerPos, float radius, bool isGoldBlast, int customDamage = -1)
            => _hazards.Resolve(attackId, attackerPos, radius, isGoldBlast, customDamage);

        public bool ResolveBossAttackForTest(int attackId, Vector3 bossPos, float radius, bool isGoldBlast)
            => _hazards.Resolve(attackId, bossPos, radius, isGoldBlast);

        public bool ApplyBossDamage(int damage, float toughnessDamage, bool interruptGold, DamagePopKind kind, Vector3? popPos = null, bool suppressBreakDialogue = false)
            => _boss != null && ApplyDamageToTarget(_boss, damage, toughnessDamage, interruptGold, kind, popPos, suppressBreakDialogue);

        public bool ApplyDamageToTarget(
            ICombatTarget target,
            int damage,
            float toughnessDamage,
            bool interruptGold,
            DamagePopKind kind,
            Vector3? popPos = null,
            bool suppressBreakDialogue = false)
        {
            if (target == null || !target.IsAlive) return false;
            if (damage > _maxSingleHit) _maxSingleHit = damage;
            DamageDealt?.Invoke(damage);
            if (_lab != null && !_applyingOverflowDamage) _lab.OnDamageDealt(ActiveCharacterId, damage);

            float jitterX = ((_nextPayloadId + damage) % 5 - 2) * 0.28f;
            Vector3 pos = popPos ?? (target.Position + new Vector3(jitterX, target.AimHeight + 0.7f, 0f));
            if (_eventBus != null) _eventBus.PublishDamagePop(pos, damage, kind);

            bool prevSuppress = _suppressBreakDialogue;
            _suppressBreakDialogue = suppressBreakDialogue;
            try
            {
                bool broke = target.ApplyDamage(damage, toughnessDamage, interruptGold);
                if (!target.IsAlive) _contextManager.NotifyEntityDied(target.EntityId);
                return broke;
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

        public void TryPublishDialogue(DialogueTrigger trigger, int crystalsAwarded = 0, string speakerOverride = null)
        {
            DialogueContext ctx = BuildDialogueContext();
            ctx.CrystalsAwarded = crystalsAwarded;
            if (!string.IsNullOrEmpty(speakerOverride)) ctx.ActiveCharacterId = speakerOverride;
            TryPublishDialogue(trigger, ctx);
        }

        public void TryPublishDialogue(DialogueTrigger trigger, in DialogueContext context)
        {
            DialogueLine line = _dialogueProvider.TryProduceLine(trigger, context, Time.unscaledTimeAsDouble);
            if (line != null && _eventBus != null) _eventBus.PublishDialogueLine(line);
        }

        public void TriggerLocalHitstop(float unscaledSeconds, ICombatTarget target = null)
        {
            _localAnimatorHitstopRemaining = Mathf.Max(_localAnimatorHitstopRemaining, unscaledSeconds);
            if (_locomotionAnimator != null && _locomotionAnimator.BoundAnimator != null) _locomotionAnimator.BoundAnimator.speed = 0f;
            if (target != null) target.PauseVisualForHitstop(unscaledSeconds);
            else if (_boss != null) _boss.PauseVisualForHitstop(unscaledSeconds);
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
            if (frame.ResetRequested && _sandboxAutoResetOnStart)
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

            if (frame.ToggleExperimentalLabRequested && _lab != null)
            {
                _lab.CycleMode();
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
            bool inCombat = _mover != null
                ? _targets.HasAnyEngagedNearby(_mover.transform.position, _sandboxAutoResetOnStart ? 60f : 22f, _sandboxAutoResetOnStart ? 8f : 4.5f)
                : _targets.HasAnyAlive();
            if (!inCombat) _tokenPool.RegenerateOutOfCombat(dt, _outOfCombatRegenPerSecond);
        }

        private void ProcessBufferedActions(bool cinematicPlaying)
        {
            if (cinematicPlaying) return;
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
                else if (expired[i].Type == PayloadType.FieldZone) _orbTracker.Consume(expired[i].Id, Vector3.zero);
            }
        }

        private void HandleBossAttackResolved(int attackId, Vector3 bossPos, float radius, bool isGoldBlast)
        {
            int dmg = _boss != null ? (isGoldBlast ? _boss.EffectiveGoldBlastDamage : _boss.EffectiveRedSlamDamage) : -1;
            bool tookHit = _hazards.Resolve(attackId, bossPos, radius, isGoldBlast, dmg);
            if (tookHit && _lab != null) _lab.OnPlayerHitByBoss();
        }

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

        private void HandlePerfectDodged()
        {
            PerfectDodgeRecorded?.Invoke();
            if (_mover != null) _modRunner.TriggerPerfectDodgePassiveMark(_mover.transform.position);
            TryPublishDialogue(DialogueTrigger.PerfectDodge);
        }

        private void HandlePlayerDowned()
        {
            PlayerDownedEvent?.Invoke();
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
            GoldInterruptCount = _goldInterruptCount,
            TotalHandoffCount = _totalHandoffCount,
            PerfectDodgeCount = _hazards != null ? _hazards.PerfectDodgeCount : 0,
            ClearSeconds = _encounterElapsed
        };

        private void RestoreLocalAnimatorSpeed()
        {
            if (_locomotionAnimator != null && _locomotionAnimator.BoundAnimator != null) _locomotionAnimator.BoundAnimator.speed = 1f;
        }

        private void SyncTargetMarkVisuals()
        {
            ContextPayload mark = FindActiveTargetMark();
            IReadOnlyList<ICombatTarget> all = _targets.AllTargets;
            for (int i = 0; i < all.Count; i++)
            {
                ICombatTarget t = all[i];
                if (t == null) continue;
                int stacks = 0;
                if (mark != null)
                {
                    for (int m = 0; m < mark.TargetEntityIds.Count; m++)
                    {
                        if (mark.TargetEntityIds[m] == t.EntityId) { stacks = mark.RecordedHits; break; }
                    }
                }

                t.UpdateMarkVisual(stacks);
            }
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

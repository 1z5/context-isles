using System;
using ContextIsles.Domain.Combat;
using UnityEngine;

namespace ContextIsles.Runtime.Combat
{
    /// <summary>
    /// M1/M2 Boss "OOM Construct" implementing <see cref="ICombatTarget"/>:
    /// Red Slam (gap-close opener), Gold Charge (2.8s default / 2.5s F8 challenge), player-relative Blink,
    /// and two-tier break (Stagger 2.5s/1.25x vs Gold Interrupt OverloadBreak 5.0s/1.55x).
    /// </summary>
    public sealed class BossHallucinationController : MonoBehaviour, ICombatTarget
    {
        public const int BossEntityId = 1001;
        private const float HitFlashDuration = 0.11f;

        [Header("References")]
        [SerializeField] private CombatEventBus _eventBus;
        [SerializeField] private Transform _playerTransform;
        [SerializeField] private Renderer _coreRenderer;
        [SerializeField] private Renderer _telegraphRingRenderer;
        [SerializeField] private Transform _orbitRing;
        [SerializeField] private Transform[] _markPips = Array.Empty<Transform>();

        [Header("Stats")]
        [SerializeField] private int _maxHp = 3600;
        [SerializeField] private float _maxToughness = 220f;
        [SerializeField] private float _chaseSpeed = 4.2f;
        [SerializeField] private float _redTelegraphSeconds = 1.0f;
        [SerializeField] private float _redSlamRadius = 5.2f;
        [SerializeField] private float _goldTelegraphSeconds = CombatBalanceDefaults.BossGoldTelegraphDefaultSeconds;
        [SerializeField] private float _goldBlastRadius = 13f;
        [SerializeField] private float _staggerBreakDurationSeconds = CombatBalanceDefaults.BossStaggerBreakDurationSeconds;
        [SerializeField] private float _overloadBreakDurationSeconds = CombatBalanceDefaults.BossOverloadBreakDurationSeconds;

        [Header("Arena & Blink")]
        [SerializeField] private float _blinkDistance = 13f;
        [SerializeField] private float _arenaHalfExtent = 18.5f;
        [SerializeField] private Vector3 _arenaCenter;

        private BossCombatState _state = BossCombatState.IdleMove;
        private BossBreakKind _breakKind = BossBreakKind.None;
        private int _currentHp;
        private float _currentToughness;
        private float _stateTimer;
        private float _stateDuration = 1.1f;
        private int _attackPatternIndex;
        private int _nextAttackInstanceId = 1;
        private float _hitFlashRemaining;
        private float _localHitstopRemaining;
        private float _slowRemaining;
        private bool _aiPausedForTest;
        private bool _isSleeping;
        private bool _uiPaused;
        private bool _phase2Triggered;
        private Vector3 _spawnPosition;
        private BossVisualPresenter _visuals;

        public int EntityId => BossEntityId;
        public string DisplayName => "死循环哨卫 · OOM 构造体";
        public bool IsAlive => gameObject.activeInHierarchy && _state != BossCombatState.Defeated;
        public bool IsCombatEligible => IsAlive && !_isSleeping;
        public bool IsBoss => true;
        public bool IsElite => false;
        public bool EnableHardenedShell { get; set; }
        public bool HasHardenedShell => EnableHardenedShell && IsAlive && !IsBroken;
        public int EffectiveRedSlamDamage => EnableHardenedShell ? 195 : 140;
        public int EffectiveGoldBlastDamage => EnableHardenedShell ? 360 : 260;
        public Vector3 Position => transform.position;
        public float BodyRadius => 1.0f;
        public float AimHeight => 1.85f;
        public Transform TargetTransform => transform;

        public BossCombatState CurrentState => _state;
        public BossBreakKind CurrentBreakKind => _state == BossCombatState.Broken ? _breakKind : BossBreakKind.None;
        public int CurrentHp => _currentHp;
        public int MaxHp => _maxHp;
        public float CurrentToughness => _currentToughness;
        public float MaxToughness => _maxToughness;
        public bool IsBroken => _state == BossCombatState.Broken;
        public bool IsOverloadBroken => CurrentBreakKind == BossBreakKind.OverloadBreak;
        public bool IsInGoldTelegraph => _state == BossCombatState.GoldChargeTelegraph;
        public bool IsDefeated => _state == BossCombatState.Defeated;
        public float GoldTelegraphDurationSeconds => _goldTelegraphSeconds;
        public float GoldBlastRadius => _goldBlastRadius;
        public float RedSlamRadius => _redSlamRadius;
        public float TelegraphRingRadius => _visuals != null ? _visuals.TelegraphRingRadius : 0f;
        public float ActiveRingRecoilMagnitude => _visuals != null ? _visuals.ActiveRingRecoilMagnitude : 0f;
        public int LastAttackInstanceId => _nextAttackInstanceId;

        public event Action<int, Vector3, float, bool> BossAttackResolved;
        public event Action BossBroken;
        public event Action BossDefeated;

#if UNITY_EDITOR
        public void ConfigureForEditor(
            CombatEventBus eventBus,
            Transform playerTransform,
            Renderer coreRenderer,
            Renderer telegraphRingRenderer,
            Transform orbitRing,
            Transform[] markPips)
        {
            _eventBus = eventBus;
            _playerTransform = playerTransform;
            _coreRenderer = coreRenderer;
            _telegraphRingRenderer = telegraphRingRenderer;
            _orbitRing = orbitRing;
            _markPips = markPips ?? Array.Empty<Transform>();
        }

        public void ConfigureArenaForEditor(Vector3 arenaCenter, float halfExtent, float blinkDistance = 11.5f)
        {
            _arenaCenter = arenaCenter;
            _arenaHalfExtent = halfExtent;
            _blinkDistance = blinkDistance;
        }

        public void ConfigureStatsForEditor(int maxHp, float maxToughness)
        {
            _maxHp = Mathf.Max(100, maxHp);
            _maxToughness = Mathf.Max(20f, maxToughness);
        }
#endif

        private void Awake()
        {
            _spawnPosition = transform.position;
            EnableHardenedShell = _maxHp >= 4500;
            _visuals = new BossVisualPresenter(_coreRenderer, _telegraphRingRenderer, _orbitRing, _markPips);
            ResetEncounter();
        }

        private void OnDestroy()
        {
            if (_visuals != null) _visuals.Dispose();
        }

        public void ResetEncounter()
        {
            transform.position = _spawnPosition;
            _currentHp = _maxHp;
            _currentToughness = _maxToughness;
            _breakKind = BossBreakKind.None;
            _attackPatternIndex = 0;
            _hitFlashRemaining = 0f;
            _localHitstopRemaining = 0f;
            _slowRemaining = 0f;
            _phase2Triggered = false;
            _uiPaused = false;
            if (_visuals != null) _visuals.ResetHitFeedback();
            EnterState(BossCombatState.IdleMove, 1.1f);
            UpdateMarkVisual(0);
            PublishTelemetry();
        }

        public float ToggleGoldTelegraphDuration()
        {
            _goldTelegraphSeconds = Mathf.Abs(_goldTelegraphSeconds - CombatBalanceDefaults.BossGoldTelegraphDefaultSeconds) < 0.05f
                ? CombatBalanceDefaults.BossGoldTelegraphChallengeSeconds
                : CombatBalanceDefaults.BossGoldTelegraphDefaultSeconds;
            PublishTelemetry();
            return _goldTelegraphSeconds;
        }

        public void PauseAiForTest(bool paused) => _aiPausedForTest = paused;
        public void SetSleeping(bool sleeping) => _isSleeping = sleeping;
        public void SetUiPaused(bool paused) => _uiPaused = paused;

        public void ForceTelegraphForTest(BossCombatState state, float customDuration = -1f)
        {
            float duration;
            switch (state)
            {
                case BossCombatState.GoldChargeTelegraph: duration = _goldTelegraphSeconds; break;
                case BossCombatState.RedSlamTelegraph: duration = _redTelegraphSeconds; break;
                case BossCombatState.Broken:
                    _breakKind = BossBreakKind.OverloadBreak;
                    duration = _overloadBreakDurationSeconds;
                    break;
                default: duration = 1.5f; break;
            }

            EnterState(state, customDuration > 0f ? customDuration : duration);
        }

        public Vector3 ForceBlinkForTest()
        {
            PerformBlinkReposition();
            return transform.position;
        }

        public void PauseVisualForHitstop(float unscaledSeconds)
            => _localHitstopRemaining = Mathf.Max(_localHitstopRemaining, unscaledSeconds);

        public void UpdateMarkVisual(int activeStacks)
        {
            if (_visuals != null) _visuals.UpdateMarkPips(activeStacks);
        }

        public void ApplyPull(Vector3 pullCenter, float maxPullMeters) { /* Bosses resist vortex pull. */ }

        public void ApplySlow(float durationSeconds)
            => _slowRemaining = Mathf.Max(_slowRemaining, durationSeconds);

        public bool ApplyDamage(int damage, float toughnessDamage, bool interruptGoldTelegraph)
        {
            if (_state == BossCombatState.Defeated) return false;

            _currentHp = Mathf.Max(0, _currentHp - Mathf.Max(0, damage));
            _hitFlashRemaining = HitFlashDuration;

            bool triggeredBreak = false;
            if (interruptGoldTelegraph && _state == BossCombatState.GoldChargeTelegraph)
            {
                EnterBrokenState(BossBreakKind.OverloadBreak);
                triggeredBreak = true;
            }
            else if (_state != BossCombatState.Broken && toughnessDamage > 0f)
            {
                bool goldHyperArmor = EnableHardenedShell && _state == BossCombatState.GoldChargeTelegraph;
                float minToughness = goldHyperArmor ? 1f : 0f;
                _currentToughness = Mathf.Max(minToughness, _currentToughness - toughnessDamage);
                if (!goldHyperArmor && _currentToughness <= 0.01f)
                {
                    EnterBrokenState(BossBreakKind.Stagger);
                    triggeredBreak = true;
                }
            }

            if (_currentHp <= 0)
            {
                _breakKind = BossBreakKind.None;
                EnterState(BossCombatState.Defeated, 999f);
                UpdateMarkVisual(0);
                CombatVfxPrimitives.SpawnExpandingRing(transform.position + Vector3.up, BossVisualPresenter.GoldAlertColor, 0.8f, 8f, 0.6f);
                BossDefeated?.Invoke();
            }
            else
            {
                if (_visuals != null)
                {
                    Vector3 worldPush = _playerTransform != null
                        ? (transform.position - _playerTransform.position)
                        : -transform.forward;
                    worldPush.y = 0f;
                    Vector3 localPush = worldPush.sqrMagnitude > 0.0001f
                        ? transform.InverseTransformDirection(worldPush.normalized)
                        : Vector3.back;
                    float recoilStrength = triggeredBreak
                        ? 1.35f
                        : ((toughnessDamage >= 18f || damage >= 100) ? 1.18f : ((toughnessDamage >= 7.5f || damage >= 30) ? 0.88f : 0.58f));
                    _visuals.TriggerHitReaction(localPush, recoilStrength, triggeredBreak);
                    _visuals.UpdateTint(_state, _breakKind, 1f);
                }

                if (!_phase2Triggered && _maxHp >= 4500 && _currentHp <= _maxHp / 2 && _state != BossCombatState.Broken)
                {
                    _phase2Triggered = true;
                    EnterState(BossCombatState.GoldChargeTelegraph, _goldTelegraphSeconds);
                    if (_eventBus != null)
                    {
                        _eventBus.PublishStatusBanner("OOM 构造体进入二阶段过载！准备 [E→R] 黄金接力打断金光！");
                    }
                }
            }

            PublishTelemetry();
            return triggeredBreak;
        }

        private void Update()
        {
            if (_uiPaused) return;
            if (_hitFlashRemaining > 0f) _hitFlashRemaining = Mathf.Max(0f, _hitFlashRemaining - Time.unscaledDeltaTime);

            bool visualHitstop = _localHitstopRemaining > 0f;
            if (visualHitstop)
            {
                _localHitstopRemaining = Mathf.Max(0f, _localHitstopRemaining - Time.unscaledDeltaTime);
            }

            float dt = Time.deltaTime;
            if (_slowRemaining > 0f) _slowRemaining = Mathf.Max(0f, _slowRemaining - dt);
            if (!visualHitstop) _visuals.Spin(_state, dt);
            _visuals.TickHitFeedback(dt, visualHitstop);
            if (!_aiPausedForTest && _state != BossCombatState.Defeated) TickStateMachine(dt);

            _visuals.UpdateTelegraphProgress(_stateDuration > 0.001f ? _stateTimer / _stateDuration : 0f);
            _visuals.UpdateTint(_state, _breakKind, _hitFlashRemaining / HitFlashDuration);
            PublishTelemetry();
        }

        private void TickStateMachine(float dt)
        {
            _stateTimer += dt;
            switch (_state)
            {
                case BossCombatState.IdleMove:
                    ChasePlayer(dt);
                    if (_stateTimer >= _stateDuration) StartNextAttack();
                    break;
                case BossCombatState.RedSlamTelegraph:
                    if (_stateTimer >= _stateDuration)
                    {
                        ResolveAttack(_redSlamRadius, false, BossVisualPresenter.RedAlertColor, 0.35f);
                        EnterState(BossCombatState.IdleMove, EnableHardenedShell ? 1.50f : 2.0f);
                    }
                    break;
                case BossCombatState.GoldChargeTelegraph:
                    if (_stateTimer >= _stateDuration)
                    {
                        ResolveAttack(_goldBlastRadius, true, BossVisualPresenter.GoldAlertColor, 0.45f);
                        EnterState(BossCombatState.IdleMove, EnableHardenedShell ? 1.60f : 2.2f);
                    }
                    break;
                case BossCombatState.BlinkDash:
                    if (_stateTimer >= _stateDuration)
                    {
                        PerformBlinkReposition();
                        EnterState(BossCombatState.IdleMove, EnableHardenedShell ? 1.15f : 1.5f);
                    }
                    break;
                case BossCombatState.Broken:
                    if (_stateTimer >= _stateDuration)
                    {
                        _breakKind = BossBreakKind.None;
                        _currentToughness = _maxToughness;
                        EnterState(BossCombatState.IdleMove, 1.4f);
                    }
                    break;
            }
        }

        private void ChasePlayer(float dt)
        {
            if (_playerTransform == null) return;
            Vector3 toPlayer = _playerTransform.position - transform.position;
            toPlayer.y = 0f;
            float speed = _slowRemaining > 0f ? _chaseSpeed * 0.72f : _chaseSpeed;
            if (toPlayer.magnitude > 3.8f) transform.position += toPlayer.normalized * (speed * dt);
        }

        private void ResolveAttack(float radius, bool isGold, Color vfxColor, float vfxSeconds)
        {
            int attackId = ++_nextAttackInstanceId;
            CombatVfxPrimitives.SpawnExpandingRing(transform.position + Vector3.up * 0.15f, vfxColor, 0.8f, radius * 2f, vfxSeconds);
            BossAttackResolved?.Invoke(attackId, transform.position, radius, isGold);
        }

        private void StartNextAttack()
        {
            int step = _attackPatternIndex % 3;
            _attackPatternIndex++;
            float dist = _playerTransform != null ? BossArenaNavigation.FlatDistance(transform.position, _playerTransform.position) : 0f;

            if (step == 0)
            {
                if (dist > _redSlamRadius + 1.0f) PerformGapCloseBlink(3.2f);
                EnterState(BossCombatState.RedSlamTelegraph, _redTelegraphSeconds);
            }
            else if (step == 1)
            {
                if (dist > _goldBlastRadius - 0.5f) PerformGapCloseBlink(9.0f);
                EnterState(BossCombatState.GoldChargeTelegraph, _goldTelegraphSeconds);
            }
            else
            {
                EnterState(BossCombatState.BlinkDash, 0.45f);
            }
        }

        private void PerformGapCloseBlink(float standOffMeters)
        {
            if (_playerTransform == null) return;
            CombatVfxPrimitives.SpawnExpandingRing(transform.position + Vector3.up, BossVisualPresenter.BaseCoreColor, 0.5f, 3.2f, 0.24f);
            transform.position = BossArenaNavigation.ComputeGapClosePosition(
                transform.position, _playerTransform.position, _arenaCenter, standOffMeters, _arenaHalfExtent);
            CombatVfxPrimitives.SpawnExpandingRing(transform.position + Vector3.up, BossVisualPresenter.RedAlertColor, 0.5f, 3.2f, 0.24f);
        }

        private void PerformBlinkReposition()
        {
            CombatVfxPrimitives.SpawnExpandingRing(transform.position + Vector3.up, BossVisualPresenter.BaseCoreColor, 0.5f, 3.5f, 0.25f);
            Vector3 playerPos = _playerTransform != null ? _playerTransform.position : _arenaCenter;
            transform.position = BossArenaNavigation.ComputeEscapeBlinkPosition(
                transform.position, playerPos, _arenaCenter, _blinkDistance, _arenaHalfExtent);
            CombatVfxPrimitives.SpawnExpandingRing(transform.position + Vector3.up, BossVisualPresenter.BaseCoreColor, 0.5f, 3.5f, 0.25f);
        }

        private void EnterBrokenState(BossBreakKind kind)
        {
            _breakKind = kind;
            _currentToughness = 0f;
            float duration = kind == BossBreakKind.OverloadBreak ? _overloadBreakDurationSeconds : _staggerBreakDurationSeconds;
            EnterState(BossCombatState.Broken, duration);
            Color ringColor = kind == BossBreakKind.OverloadBreak ? BossVisualPresenter.BrokenColor : BossVisualPresenter.StaggerColor;
            CombatVfxPrimitives.SpawnExpandingRing(transform.position + Vector3.up, ringColor, 0.6f, kind == BossBreakKind.OverloadBreak ? 7.2f : 4.5f, 0.45f);
            BossBroken?.Invoke();
        }

        private void EnterState(BossCombatState next, float duration)
        {
            _state = next;
            if (next != BossCombatState.Broken) _breakKind = BossBreakKind.None;
            _stateTimer = 0f;
            _stateDuration = Mathf.Max(0.05f, duration);
            if (_visuals != null) _visuals.ShowTelegraphFor(next, _redSlamRadius, _goldBlastRadius);
        }

        private void PublishTelemetry()
        {
            if (_eventBus == null) return;
            _eventBus.PublishBossTelemetry(new BossTelemetrySnapshot
            {
                State = _state,
                BreakKind = CurrentBreakKind,
                StateProgress = Mathf.Clamp01(_stateTimer / _stateDuration),
                StateRemainingSeconds = Mathf.Max(0f, _stateDuration - _stateTimer),
                CurrentHp = _currentHp,
                MaxHp = _maxHp,
                CurrentToughness = _currentToughness,
                MaxToughness = _maxToughness,
                GoldTelegraphDurationSeconds = _goldTelegraphSeconds
            });
        }
    }
}

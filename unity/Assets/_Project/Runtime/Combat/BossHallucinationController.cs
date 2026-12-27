using System;
using ContextIsles.Domain.Combat;
using UnityEngine;

namespace ContextIsles.Runtime.Combat
{
    /// <summary>
    /// M1 prototype Boss "OOM Construct": Red Slam, Gold Charge (2.5s / 2.8s toggle), Blink Reposition,
    /// plus regular Toughness break. Every hazard keeps at least two valid answers (docs/01 §七).
    /// Presentation lives in <see cref="BossVisualPresenter"/>.
    /// </summary>
    public sealed class BossHallucinationController : MonoBehaviour
    {
        public const int BossEntityId = 1001;

        private static readonly float[] BlinkAngleCandidates = { 0f, 50f, -50f, 100f, -100f, 150f, -150f };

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

        [Header("Blink")]
        [SerializeField] private float _blinkDistance = 13f;
        [SerializeField] private float _arenaHalfExtent = 18.5f;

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
        private bool _aiPausedForTest;
        private Vector3 _spawnPosition;
        private BossVisualPresenter _visuals;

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
#endif

        private void Awake()
        {
            _spawnPosition = transform.position;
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
        {
            _localHitstopRemaining = Mathf.Max(_localHitstopRemaining, unscaledSeconds);
        }

        public void UpdateMarkVisual(int activeStacks)
        {
            if (_visuals != null) _visuals.UpdateMarkPips(activeStacks);
        }

        public bool ApplyDamage(int damage, float toughnessDamage, bool interruptGoldTelegraph)
        {
            if (_state == BossCombatState.Defeated) return false;

            _currentHp = Mathf.Max(0, _currentHp - Mathf.Max(0, damage));
            _hitFlashRemaining = 0.08f;

            bool triggeredBreak = false;
            if (interruptGoldTelegraph && _state == BossCombatState.GoldChargeTelegraph)
            {
                EnterBrokenState(BossBreakKind.OverloadBreak);
                triggeredBreak = true;
            }
            else if (_state != BossCombatState.Broken && toughnessDamage > 0f)
            {
                _currentToughness = Mathf.Max(0f, _currentToughness - toughnessDamage);
                if (_currentToughness <= 0.01f)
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

            PublishTelemetry();
            return triggeredBreak;
        }

        private void Update()
        {
            if (_hitFlashRemaining > 0f) _hitFlashRemaining = Mathf.Max(0f, _hitFlashRemaining - Time.unscaledDeltaTime);

            if (_localHitstopRemaining > 0f)
            {
                _localHitstopRemaining = Mathf.Max(0f, _localHitstopRemaining - Time.unscaledDeltaTime);
                _visuals.UpdateTint(_state, _breakKind, _hitFlashRemaining > 0f);
                return;
            }

            float dt = Time.deltaTime;
            _visuals.Spin(_state, dt);
            if (!_aiPausedForTest && _state != BossCombatState.Defeated) TickStateMachine(dt);

            _visuals.UpdateTelegraphProgress(_stateDuration > 0.001f ? _stateTimer / _stateDuration : 0f);
            _visuals.UpdateTint(_state, _breakKind, _hitFlashRemaining > 0f);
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
                        EnterState(BossCombatState.IdleMove, 2.0f);
                    }
                    break;
                case BossCombatState.GoldChargeTelegraph:
                    if (_stateTimer >= _stateDuration)
                    {
                        ResolveAttack(_goldBlastRadius, true, BossVisualPresenter.GoldAlertColor, 0.45f);
                        EnterState(BossCombatState.IdleMove, 2.2f);
                    }
                    break;
                case BossCombatState.BlinkDash:
                    if (_stateTimer >= _stateDuration)
                    {
                        PerformBlinkReposition();
                        EnterState(BossCombatState.IdleMove, 1.5f);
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
            if (toPlayer.magnitude > 3.8f) transform.position += toPlayer.normalized * (_chaseSpeed * dt);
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
            float distToPlayer = FlatDistanceToPlayer();

            if (step == 0)
            {
                // Distance-aware opener: gap-close before Red Slam so ranged stationary players must dodge or move.
                if (distToPlayer > _redSlamRadius + 1.0f) PerformGapCloseBlink(3.2f);
                EnterState(BossCombatState.RedSlamTelegraph, _redTelegraphSeconds);
            }
            else if (step == 1)
            {
                if (distToPlayer > _goldBlastRadius - 0.5f) PerformGapCloseBlink(9.0f);
                EnterState(BossCombatState.GoldChargeTelegraph, _goldTelegraphSeconds);
            }
            else
            {
                EnterState(BossCombatState.BlinkDash, 0.45f);
            }
        }

        private float FlatDistanceToPlayer()
        {
            if (_playerTransform == null) return 0f;
            Vector3 delta = _playerTransform.position - transform.position;
            delta.y = 0f;
            return delta.magnitude;
        }

        private void PerformGapCloseBlink(float standOffMeters)
        {
            if (_playerTransform == null) return;
            CombatVfxPrimitives.SpawnExpandingRing(transform.position + Vector3.up, BossVisualPresenter.BaseCoreColor, 0.5f, 3.2f, 0.24f);

            Vector3 player = _playerTransform.position;
            player.y = 0f;
            Vector3 towardBoss = transform.position - player;
            towardBoss.y = 0f;
            Vector3 dir = towardBoss.sqrMagnitude > 0.01f ? towardBoss.normalized : Vector3.forward;

            Vector3 landing = player + dir * standOffMeters;
            landing.x = Mathf.Clamp(landing.x, -_arenaHalfExtent, _arenaHalfExtent);
            landing.z = Mathf.Clamp(landing.z, -_arenaHalfExtent, _arenaHalfExtent);
            landing.y = 0f;
            transform.position = landing;

            CombatVfxPrimitives.SpawnExpandingRing(transform.position + Vector3.up, BossVisualPresenter.RedAlertColor, 0.5f, 3.2f, 0.24f);
        }

        /// <summary>
        /// Repositions relative to the PLAYER (not the world origin): tries the direction away from the player first,
        /// then fans out, clamped to the arena, keeping the candidate that ends up farthest from the player.
        /// </summary>
        private void PerformBlinkReposition()
        {
            CombatVfxPrimitives.SpawnExpandingRing(transform.position + Vector3.up, BossVisualPresenter.BaseCoreColor, 0.5f, 3.5f, 0.25f);

            Vector3 player = _playerTransform != null ? _playerTransform.position : Vector3.zero;
            player.y = 0f;
            Vector3 away = transform.position - player;
            away.y = 0f;
            Vector3 baseDir = away.sqrMagnitude > 0.25f ? away.normalized : Vector3.forward;

            Vector3 best = transform.position;
            float bestDist = -1f;
            for (int i = 0; i < BlinkAngleCandidates.Length; i++)
            {
                Vector3 dir = Quaternion.Euler(0f, BlinkAngleCandidates[i], 0f) * baseDir;
                Vector3 candidate = player + dir * _blinkDistance;
                candidate.x = Mathf.Clamp(candidate.x, -_arenaHalfExtent, _arenaHalfExtent);
                candidate.z = Mathf.Clamp(candidate.z, -_arenaHalfExtent, _arenaHalfExtent);
                candidate.y = 0f;

                float d = Vector3.Distance(candidate, player);
                if (d > bestDist + 0.01f)
                {
                    best = candidate;
                    bestDist = d;
                }

                if (d >= _blinkDistance - 0.01f) break;
            }

            transform.position = best;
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

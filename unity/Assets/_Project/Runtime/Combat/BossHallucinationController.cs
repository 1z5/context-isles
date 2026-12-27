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
        [SerializeField] private int _maxHp = 2200;
        [SerializeField] private float _maxToughness = 100f;
        [SerializeField] private float _redTelegraphSeconds = 1.0f;
        [SerializeField] private float _redSlamRadius = 5.2f;
        [SerializeField] private float _goldTelegraphSeconds = CombatBalanceDefaults.BossGoldTelegraphBaselineSeconds;
        [SerializeField] private float _goldBlastRadius = 13f;
        [SerializeField] private float _breakDurationSeconds = CombatBalanceDefaults.BossBreakDurationSeconds;

        [Header("Blink")]
        [SerializeField] private float _blinkDistance = 13f;
        [SerializeField] private float _arenaHalfExtent = 18.5f;

        private BossCombatState _state = BossCombatState.IdleMove;
        private int _currentHp;
        private float _currentToughness;
        private float _stateTimer;
        private float _stateDuration = 2.0f;
        private int _attackPatternIndex;
        private int _nextAttackInstanceId = 1;
        private float _hitFlashRemaining;
        private float _localHitstopRemaining;
        private bool _aiPausedForTest;
        private Vector3 _spawnPosition;
        private BossVisualPresenter _visuals;

        public BossCombatState CurrentState => _state;
        public int CurrentHp => _currentHp;
        public int MaxHp => _maxHp;
        public float CurrentToughness => _currentToughness;
        public float MaxToughness => _maxToughness;
        public bool IsBroken => _state == BossCombatState.Broken;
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
            _attackPatternIndex = 0;
            _hitFlashRemaining = 0f;
            _localHitstopRemaining = 0f;
            EnterState(BossCombatState.IdleMove, 1.8f);
            UpdateMarkVisual(0);
            PublishTelemetry();
        }

        public float ToggleGoldTelegraphDuration()
        {
            _goldTelegraphSeconds = Mathf.Abs(_goldTelegraphSeconds - CombatBalanceDefaults.BossGoldTelegraphBaselineSeconds) < 0.05f
                ? CombatBalanceDefaults.BossGoldTelegraphAltSeconds
                : CombatBalanceDefaults.BossGoldTelegraphBaselineSeconds;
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
                case BossCombatState.Broken: duration = _breakDurationSeconds; break;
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
                EnterBrokenState();
                triggeredBreak = true;
            }
            else if (_state != BossCombatState.Broken && toughnessDamage > 0f)
            {
                _currentToughness = Mathf.Max(0f, _currentToughness - toughnessDamage);
                if (_currentToughness <= 0.01f)
                {
                    EnterBrokenState();
                    triggeredBreak = true;
                }
            }

            if (_currentHp <= 0)
            {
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
                _visuals.UpdateTint(_state, _hitFlashRemaining > 0f);
                return;
            }

            float dt = Time.deltaTime;
            _visuals.Spin(_state, dt);
            if (!_aiPausedForTest && _state != BossCombatState.Defeated) TickStateMachine(dt);

            _visuals.UpdateTint(_state, _hitFlashRemaining > 0f);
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
                        _currentToughness = _maxToughness;
                        EnterState(BossCombatState.IdleMove, 1.6f);
                    }
                    break;
            }
        }

        private void ChasePlayer(float dt)
        {
            if (_playerTransform == null) return;
            Vector3 toPlayer = _playerTransform.position - transform.position;
            toPlayer.y = 0f;
            if (toPlayer.magnitude > 4.2f) transform.position += toPlayer.normalized * (2.6f * dt);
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
            if (step == 0) EnterState(BossCombatState.RedSlamTelegraph, _redTelegraphSeconds);
            else if (step == 1) EnterState(BossCombatState.GoldChargeTelegraph, _goldTelegraphSeconds);
            else EnterState(BossCombatState.BlinkDash, 0.45f);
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

        private void EnterBrokenState()
        {
            _currentToughness = 0f;
            EnterState(BossCombatState.Broken, _breakDurationSeconds);
            CombatVfxPrimitives.SpawnExpandingRing(transform.position + Vector3.up, BossVisualPresenter.BrokenColor, 0.6f, 6.5f, 0.45f);
            BossBroken?.Invoke();
        }

        private void EnterState(BossCombatState next, float duration)
        {
            _state = next;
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

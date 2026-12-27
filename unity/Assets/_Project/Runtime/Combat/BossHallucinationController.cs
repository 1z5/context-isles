using System;
using ContextIsles.Domain.Combat;
using UnityEngine;

namespace ContextIsles.Runtime.Combat
{
    /// <summary>
    /// M1 prototype Boss: "OOM Construct" (geometric crystalline boss with 3 signature attacks:
    /// Red Slam, Gold Charge [2.5s / 2.8s toggleable], and Blink Reposition) plus regular Toughness break.
    /// Every hazard offers at least two valid counterplays (conservative + high-reward).
    /// </summary>
    public sealed class BossHallucinationController : MonoBehaviour
    {
        public const int BossEntityId = 1001;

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
        [SerializeField] private float _breakDurationSeconds = CombatBalanceDefaults.BossBreakDurationSeconds;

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

        private Material _coreMat;
        private Material _telegraphMat;

        private static readonly Color BaseCoreColor = new Color(0.55f, 0.25f, 0.85f, 1f);
        private static readonly Color RedAlertColor = new Color(0.95f, 0.20f, 0.22f, 1f);
        private static readonly Color GoldAlertColor = new Color(1.0f, 0.82f, 0.16f, 1f);
        private static readonly Color BrokenColor = new Color(0.32f, 0.72f, 0.96f, 1f);

        public BossCombatState CurrentState => _state;
        public int CurrentHp => _currentHp;
        public int MaxHp => _maxHp;
        public float CurrentToughness => _currentToughness;
        public float MaxToughness => _maxToughness;
        public bool IsBroken => _state == BossCombatState.Broken;
        public bool IsInGoldTelegraph => _state == BossCombatState.GoldChargeTelegraph;
        public bool IsDefeated => _state == BossCombatState.Defeated;
        public float GoldTelegraphDurationSeconds => _goldTelegraphSeconds;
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
            if (_coreRenderer != null)
            {
                _coreMat = CombatVfxPrimitives.CreateUrpColorMaterial(BaseCoreColor);
                _coreRenderer.sharedMaterial = _coreMat;
            }

            if (_telegraphRingRenderer != null)
            {
                _telegraphMat = CombatVfxPrimitives.CreateUrpColorMaterial(RedAlertColor);
                _telegraphRingRenderer.sharedMaterial = _telegraphMat;
                _telegraphRingRenderer.enabled = false;
            }

            ResetEncounter();
        }

        private void OnDestroy()
        {
            if (_coreMat != null) Destroy(_coreMat);
            if (_telegraphMat != null) Destroy(_telegraphMat);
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
            if (state == BossCombatState.GoldChargeTelegraph)
            {
                EnterState(BossCombatState.GoldChargeTelegraph, customDuration > 0f ? customDuration : _goldTelegraphSeconds);
            }
            else if (state == BossCombatState.RedSlamTelegraph)
            {
                EnterState(BossCombatState.RedSlamTelegraph, customDuration > 0f ? customDuration : _redTelegraphSeconds);
            }
            else if (state == BossCombatState.Broken)
            {
                EnterState(BossCombatState.Broken, customDuration > 0f ? customDuration : _breakDurationSeconds);
            }
            else
            {
                EnterState(state, 1.5f);
            }
        }

        public void PauseVisualForHitstop(float unscaledSeconds)
        {
            _localHitstopRemaining = Mathf.Max(_localHitstopRemaining, unscaledSeconds);
        }

        public void UpdateMarkVisual(int activeStacks)
        {
            if (_markPips == null) return;
            for (int i = 0; i < _markPips.Length; i++)
            {
                if (_markPips[i] != null)
                {
                    _markPips[i].gameObject.SetActive(i < activeStacks);
                }
            }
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
                CombatVfxPrimitives.SpawnExpandingRing(transform.position + Vector3.up, GoldAlertColor, 0.8f, 8f, 0.6f);
                BossDefeated?.Invoke();
            }

            PublishTelemetry();
            return triggeredBreak;
        }

        private void Update()
        {
            if (_hitFlashRemaining > 0f)
            {
                _hitFlashRemaining = Mathf.Max(0f, _hitFlashRemaining - Time.unscaledDeltaTime);
            }

            if (_localHitstopRemaining > 0f)
            {
                _localHitstopRemaining = Mathf.Max(0f, _localHitstopRemaining - Time.unscaledDeltaTime);
                UpdateVisualTint();
                return;
            }

            float dt = Time.deltaTime;
            if (_orbitRing != null && _state != BossCombatState.Defeated)
            {
                float spin = _state == BossCombatState.Broken ? 18f : (_state == BossCombatState.GoldChargeTelegraph ? 260f : 75f);
                _orbitRing.Rotate(0f, spin * dt, 0f);
            }

            if (!_aiPausedForTest && _state != BossCombatState.Defeated)
            {
                TickStateMachine(dt);
            }

            UpdateVisualTint();
            PublishTelemetry();
        }

        private void TickStateMachine(float dt)
        {
            _stateTimer += dt;
            if (_state == BossCombatState.IdleMove && _playerTransform != null)
            {
                Vector3 toPlayer = _playerTransform.position - transform.position;
                toPlayer.y = 0f;
                if (toPlayer.magnitude > 4.2f)
                {
                    transform.position += toPlayer.normalized * (2.6f * dt);
                }

                if (_stateTimer >= _stateDuration)
                {
                    StartNextAttack();
                }
            }
            else if (_state == BossCombatState.RedSlamTelegraph)
            {
                if (_stateTimer >= _stateDuration)
                {
                    int attackId = ++_nextAttackInstanceId;
                    CombatVfxPrimitives.SpawnExpandingRing(transform.position + Vector3.up * 0.1f, RedAlertColor, 0.8f, _redSlamRadius * 2f, 0.35f);
                    BossAttackResolved?.Invoke(attackId, transform.position, _redSlamRadius, false);
                    EnterState(BossCombatState.IdleMove, 2.0f);
                }
            }
            else if (_state == BossCombatState.GoldChargeTelegraph)
            {
                if (_stateTimer >= _stateDuration)
                {
                    int attackId = ++_nextAttackInstanceId;
                    CombatVfxPrimitives.SpawnExpandingRing(transform.position + Vector3.up * 0.2f, GoldAlertColor, 1.0f, 36f, 0.45f);
                    BossAttackResolved?.Invoke(attackId, transform.position, 22f, true);
                    EnterState(BossCombatState.IdleMove, 2.2f);
                }
            }
            else if (_state == BossCombatState.BlinkDash)
            {
                if (_stateTimer >= _stateDuration)
                {
                    PerformBlinkReposition();
                    EnterState(BossCombatState.IdleMove, 1.5f);
                }
            }
            else if (_state == BossCombatState.Broken)
            {
                if (_stateTimer >= _stateDuration)
                {
                    _currentToughness = _maxToughness;
                    EnterState(BossCombatState.IdleMove, 1.6f);
                }
            }
        }

        private void StartNextAttack()
        {
            int step = _attackPatternIndex % 3;
            _attackPatternIndex++;
            if (step == 0) EnterState(BossCombatState.RedSlamTelegraph, _redTelegraphSeconds);
            else if (step == 1) EnterState(BossCombatState.GoldChargeTelegraph, _goldTelegraphSeconds);
            else EnterState(BossCombatState.BlinkDash, 0.45f);
        }

        private void PerformBlinkReposition()
        {
            CombatVfxPrimitives.SpawnExpandingRing(transform.position + Vector3.up, BaseCoreColor, 0.5f, 3.5f, 0.25f);
            Vector3 anchor = _playerTransform != null ? _playerTransform.position : Vector3.zero;
            Vector3 away = transform.position - anchor;
            away.y = 0f;
            if (away.sqrMagnitude < 0.25f) away = Vector3.forward;
            Vector3 candidate = -away.normalized * 11f;
            candidate.x = Mathf.Clamp(candidate.x, -14f, 14f);
            candidate.z = Mathf.Clamp(candidate.z, -14f, 14f);
            candidate.y = 0f;
            transform.position = candidate;
            CombatVfxPrimitives.SpawnExpandingRing(transform.position + Vector3.up, BaseCoreColor, 0.5f, 3.5f, 0.25f);
        }

        private void EnterBrokenState()
        {
            _currentToughness = 0f;
            EnterState(BossCombatState.Broken, _breakDurationSeconds);
            CombatVfxPrimitives.SpawnExpandingRing(transform.position + Vector3.up, BrokenColor, 0.6f, 6.5f, 0.45f);
            BossBroken?.Invoke();
        }

        private void EnterState(BossCombatState next, float duration)
        {
            _state = next;
            _stateTimer = 0f;
            _stateDuration = Mathf.Max(0.05f, duration);

            if (_telegraphRingRenderer != null)
            {
                bool showRed = next == BossCombatState.RedSlamTelegraph;
                bool showGold = next == BossCombatState.GoldChargeTelegraph;
                _telegraphRingRenderer.enabled = showRed || showGold;
                if (showRed)
                {
                    _telegraphRingRenderer.transform.localScale = new Vector3(_redSlamRadius * 2f, 0.03f, _redSlamRadius * 2f);
                    SetMatColor(_telegraphMat, RedAlertColor);
                }
                else if (showGold)
                {
                    _telegraphRingRenderer.transform.localScale = new Vector3(9.5f, 0.05f, 9.5f);
                    SetMatColor(_telegraphMat, GoldAlertColor);
                }
            }
        }

        private void UpdateVisualTint()
        {
            if (_coreMat == null) return;
            Color target = BaseCoreColor;
            if (_hitFlashRemaining > 0f) target = Color.white;
            else if (_state == BossCombatState.RedSlamTelegraph) target = RedAlertColor;
            else if (_state == BossCombatState.GoldChargeTelegraph) target = GoldAlertColor;
            else if (_state == BossCombatState.Broken) target = BrokenColor;
            else if (_state == BossCombatState.Defeated) target = new Color(0.25f, 0.28f, 0.34f, 1f);
            SetMatColor(_coreMat, target);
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

        private static void SetMatColor(Material mat, Color color)
        {
            if (mat == null) return;
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            else mat.color = color;
        }
    }
}

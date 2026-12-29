using System;
using ContextIsles.Domain.Combat;
using UnityEngine;

namespace ContextIsles.Runtime.Combat
{
    public enum IslandEnemyKind
    {
        Slime404 = 0,
        DriftDrone = 1,
        RuinElite = 2
    }

    /// <summary>
    /// M2 modular non-Boss enemy implementing <see cref="ICombatTarget"/>:
    /// - Slime404: Meadow mob pack, pullable by DeepSeek Q -> Claude R ZoneCollapse
    /// - DriftDrone: Ruins ranged floater, weak to Claude Mark -> DeepSeek R HomingBarrage
    /// - RuinElite: Ruins guardian with Red Slam + 2.8s Gold Charge (interruptible into OverloadBreak)
    /// </summary>
    public sealed class IslandEnemyAgent : MonoBehaviour, ICombatTarget
    {
        private static int _nextAttackId = 50000;
        private const float HitFlashDuration = 0.11f;
        private const float HitDeformDuration = 0.20f;

        private int _entityId;
        private IslandEnemyKind _kind;
        private CombatEncounterController _encounter;
        private Transform _player;
        private Vector3 _homePosition;

        private int _maxHp;
        private int _currentHp;
        private float _maxToughness;
        private float _currentToughness;
        private float _moveSpeed;
        private float _aggroRadius;
        private float _attackRange;
        private float _attackRadius;
        private int _attackDamage;

        private Renderer _bodyRenderer;
        private Renderer _telegraphRenderer;
        private Material _bodyMat;
        private Material _accentMat;
        private Material _telegraphMat;
        private Material _contactShadowMat;
        private GameObject _markHalo;
        private Material _markMat;
        private Transform _visualRoot;
        private Transform _hitDeformPivot;
        private Transform _contactShadow;
        private Vector3 _hitDeformBaseLocalPos;
        private float _contactShadowBaseDiameter;
        private Color _baseColor;

        private BossCombatState _state = BossCombatState.IdleMove;
        private BossBreakKind _breakKind = BossBreakKind.None;
        private float _stateTimer;
        private float _stateDuration = 1.4f;
        private float _hitFlashRemaining;
        private float _hitstopRemaining;
        private float _slowRemaining;
        private bool _hitDeformActive;
        private float _hitDeformElapsed;
        private float _hitDeformAmplitude;
        private float _currentHitDeformValue;
        private Vector3 _hitDeformLocalDir = Vector3.back;
        private int _patternIndex;
        private bool _phase2Triggered;
        private Vector3 _telegraphWorldCenter;

        public int EntityId => _entityId;
        public string DisplayName => _kind == IslandEnemyKind.RuinElite ? "内存泄漏精英" : (_kind == IslandEnemyKind.DriftDrone ? "漂移浮游炮" : "404 史莱姆");
        public IslandEnemyKind Kind => _kind;
        public int CurrentHp => _currentHp;
        public int MaxHp => _maxHp;
        public bool IsAlive => gameObject.activeInHierarchy && _state != BossCombatState.Defeated;
        public bool IsCombatEligible => IsAlive;
        public bool IsBoss => false;
        public bool IsElite => _kind == IslandEnemyKind.RuinElite;
        public bool HasHardenedShell => false;
        public bool IsBroken => _state == BossCombatState.Broken;
        public BossBreakKind CurrentBreakKind => _state == BossCombatState.Broken ? _breakKind : BossBreakKind.None;
        public bool IsInGoldTelegraph => _state == BossCombatState.GoldChargeTelegraph;
        public Vector3 Position => transform.position;
        public float BodyRadius => _kind == IslandEnemyKind.RuinElite ? 0.9f : 0.6f;
        public float AimHeight => _kind == IslandEnemyKind.RuinElite ? 1.8f : 1.0f;
        public Transform TargetTransform => transform;
        public float ActiveHitDeformMagnitude => _hitDeformActive ? Mathf.Abs(_currentHitDeformValue) : 0f;

        public event Action<IslandEnemyAgent> Defeated;
        public event Action<IslandEnemyAgent> ElitePhase2Triggered;

        public static IslandEnemyAgent Spawn(
            int entityId,
            IslandEnemyKind kind,
            Vector3 worldPos,
            CombatEncounterController encounter,
            Transform player)
        {
            var root = new GameObject($"Enemy_{kind}_{entityId}");
            root.transform.position = worldPos;
            IslandEnemyAgent agent = root.AddComponent<IslandEnemyAgent>();
            agent.Initialize(entityId, kind, worldPos, encounter, player);
            return agent;
        }

        private void Initialize(int entityId, IslandEnemyKind kind, Vector3 homePos, CombatEncounterController encounter, Transform player)
        {
            _entityId = entityId;
            _kind = kind;
            _homePosition = homePos;
            _encounter = encounter;
            _player = player;

            switch (kind)
            {
                case IslandEnemyKind.Slime404:
                    _maxHp = 280; _maxToughness = 55f; _moveSpeed = 3.6f; _aggroRadius = 18f;
                    _attackRange = 2.6f; _attackRadius = 2.8f; _attackDamage = 55;
                    _baseColor = new Color(0.92f, 0.30f, 0.68f, 1f);
                    BuildStylizedSlimeVisual();
                    break;
                case IslandEnemyKind.DriftDrone:
                    _maxHp = 520; _maxToughness = 70f; _moveSpeed = 3.2f; _aggroRadius = 22f;
                    _attackRange = 10.5f; _attackRadius = 2.4f; _attackDamage = 70;
                    _baseColor = new Color(0.18f, 0.72f, 0.92f, 1f);
                    BuildStylizedDroneVisual();
                    break;
                default:
                    _maxHp = 2100; _maxToughness = 200f; _moveSpeed = 3.4f; _aggroRadius = 22f;
                    _attackRange = 4.5f; _attackRadius = 4.4f; _attackDamage = 115;
                    _baseColor = new Color(0.62f, 0.16f, 0.32f, 1f);
                    BuildStylizedEliteVisual();
                    break;
            }

            _currentHp = _maxHp;
            _currentToughness = _maxToughness;
            _state = BossCombatState.IdleMove;
            _stateDuration = 1.1f + (entityId % 3) * 0.25f;
        }

        private void BuildStylizedSlimeVisual()
        {
            BuildCommonScaffold(1.45f, contactShadowRadius: 0.78f, contactShadowOpacity: 0.44f, hitDeformPivotY: 0f);
            _bodyMat = CombatVfxPrimitives.CreateEnemyToonMaterial(
                new Color(_baseColor.r, _baseColor.g, _baseColor.b, 0.86f),
                rimStrength: 0.48f,
                specStrength: 0.52f);
            _accentMat = CombatVfxPrimitives.CreateUrpColorMaterial(new Color(1.0f, 0.95f, 0.99f, 1f));

            ContextIsles.Runtime.Core.StylizedVisualLibrarySO lib = ContextIsles.Runtime.Core.StylizedVisualLibrarySO.Active;
            Mesh slimeMesh = lib != null ? lib.SlimeBodyMesh : null;
            if (slimeMesh != null)
            {
                GameObject shell = AddMeshPart(_hitDeformPivot, slimeMesh, "SlimeBody", Vector3.zero, Vector3.one * 1.05f, _bodyMat);
                _bodyRenderer = shell.GetComponent<Renderer>();
            }
            else
            {
                GameObject shell = AddPart(_hitDeformPivot, PrimitiveType.Sphere, "SlimeDome", new Vector3(0f, 0.48f, 0f), new Vector3(1.15f, 0.86f, 1.15f), _bodyMat);
                _bodyRenderer = shell.GetComponent<Renderer>();
            }

            AddPart(_hitDeformPivot, PrimitiveType.Cube, "GlitchCore", new Vector3(0f, 0.42f, 0f), new Vector3(0.32f, 0.32f, 0.32f), _accentMat).transform.localRotation = Quaternion.Euler(45f, 45f, 0f);
            AddPart(_hitDeformPivot, PrimitiveType.Sphere, "EyeL", new Vector3(-0.20f, 0.50f, 0.46f), Vector3.one * 0.13f, _accentMat);
            AddPart(_hitDeformPivot, PrimitiveType.Sphere, "EyeR", new Vector3(0.20f, 0.50f, 0.46f), Vector3.one * 0.13f, _accentMat);
        }

        private void BuildStylizedDroneVisual()
        {
            BuildCommonScaffold(2.45f, contactShadowRadius: 0.82f, contactShadowOpacity: 0.34f, hitDeformPivotY: 1.55f);
            _bodyMat = CombatVfxPrimitives.CreateEnemyToonMaterial(_baseColor, rimStrength: 0.40f, specStrength: 0.38f);
            _accentMat = CombatVfxPrimitives.CreateUrpColorMaterial(new Color(1.0f, 0.86f, 0.28f, 1f));

            ContextIsles.Runtime.Core.StylizedVisualLibrarySO lib = ContextIsles.Runtime.Core.StylizedVisualLibrarySO.Active;
            Mesh droneMesh = lib != null ? lib.DroneBodyMesh : null;
            if (droneMesh != null)
            {
                GameObject chassis = AddMeshPart(_hitDeformPivot, droneMesh, "DroneHull", Vector3.zero, Vector3.one * 1.15f, _bodyMat);
                _bodyRenderer = chassis.GetComponent<Renderer>();
                AddPart(_hitDeformPivot, PrimitiveType.Sphere, "OpticEye", new Vector3(0f, 0f, 0.44f), Vector3.one * 0.26f, _accentMat);
                return;
            }

            GameObject fallback = AddPart(_hitDeformPivot, PrimitiveType.Cube, "DroneCore", Vector3.zero, new Vector3(0.75f, 0.75f, 0.75f), _bodyMat);
            fallback.transform.localRotation = Quaternion.Euler(45f, 45f, 0f);
            _bodyRenderer = fallback.GetComponent<Renderer>();
            AddPart(_hitDeformPivot, PrimitiveType.Sphere, "OpticEye", new Vector3(0f, 0f, 0.48f), Vector3.one * 0.28f, _accentMat);
            AddPart(_hitDeformPivot, PrimitiveType.Cube, "WingL", new Vector3(-0.78f, 0f, 0f), new Vector3(0.45f, 0.14f, 0.75f), _bodyMat);
            AddPart(_hitDeformPivot, PrimitiveType.Cube, "WingR", new Vector3(0.78f, 0f, 0f), new Vector3(0.45f, 0.14f, 0.75f), _bodyMat);
        }

        private void BuildStylizedEliteVisual()
        {
            BuildCommonScaffold(3.05f, contactShadowRadius: 1.25f, contactShadowOpacity: 0.46f, hitDeformPivotY: 0f);
            _bodyMat = CombatVfxPrimitives.CreateEnemyToonMaterial(_baseColor, rimStrength: 0.36f, specStrength: 0.30f);
            _accentMat = CombatVfxPrimitives.CreateUrpColorMaterial(new Color(1.0f, 0.76f, 0.22f, 1f));

            ContextIsles.Runtime.Core.StylizedVisualLibrarySO lib = ContextIsles.Runtime.Core.StylizedVisualLibrarySO.Active;
            Mesh eliteMesh = lib != null ? lib.EliteBodyMesh : null;
            if (eliteMesh != null)
            {
                GameObject sentinel = AddMeshPart(_hitDeformPivot, eliteMesh, "SentinelArmor", Vector3.zero, Vector3.one * 1.08f, _bodyMat);
                _bodyRenderer = sentinel.GetComponent<Renderer>();
                AddPart(_hitDeformPivot, PrimitiveType.Cube, "CoreDiamond", new Vector3(0f, 1.48f, 0.48f), new Vector3(0.44f, 0.44f, 0.24f), _accentMat).transform.localRotation = Quaternion.Euler(0f, 0f, 45f);
                return;
            }

            GameObject torso = AddPart(_hitDeformPivot, PrimitiveType.Cube, "SentinelTorso", new Vector3(0f, 1.35f, 0f), new Vector3(1.1f, 1.65f, 0.95f), _bodyMat);
            _bodyRenderer = torso.GetComponent<Renderer>();
            AddPart(_hitDeformPivot, PrimitiveType.Cube, "CoreDiamond", new Vector3(0f, 1.45f, 0.45f), new Vector3(0.46f, 0.46f, 0.28f), _accentMat).transform.localRotation = Quaternion.Euler(0f, 0f, 45f);
            AddPart(_hitDeformPivot, PrimitiveType.Cube, "ShoulderL", new Vector3(-0.92f, 1.88f, 0f), new Vector3(0.58f, 0.52f, 0.72f), _bodyMat);
            AddPart(_hitDeformPivot, PrimitiveType.Cube, "ShoulderR", new Vector3(0.92f, 1.88f, 0f), new Vector3(0.58f, 0.52f, 0.72f), _bodyMat);
            AddPart(_hitDeformPivot, PrimitiveType.Cylinder, "RuneCrown", new Vector3(0f, 2.48f, 0f), new Vector3(1.15f, 0.05f, 1.15f), _accentMat);
        }

        private void BuildCommonScaffold(float markY, float contactShadowRadius, float contactShadowOpacity, float hitDeformPivotY)
        {
            var vr = new GameObject("VisualRoot");
            vr.transform.SetParent(transform, false);
            _visualRoot = vr.transform;

            var deformGo = new GameObject("HitDeformPivot");
            deformGo.transform.SetParent(_visualRoot, false);
            _hitDeformBaseLocalPos = new Vector3(0f, hitDeformPivotY, 0f);
            deformGo.transform.localPosition = _hitDeformBaseLocalPos;
            _hitDeformPivot = deformGo.transform;

            GameObject shadowGo = CombatVfxPrimitives.CreateContactShadowBlob(
                transform, contactShadowRadius, contactShadowOpacity, out _contactShadowMat, 0.025f);
            _contactShadow = shadowGo.transform;
            _contactShadowBaseDiameter = Mathf.Max(0.4f, contactShadowRadius * 2f);

            GameObject ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            ring.name = "Telegraph";
            CombatVfxPrimitives.DestroyCollider(ring);
            ring.transform.SetParent(transform, false);
            ring.transform.localPosition = new Vector3(0f, 0.04f, 0f);
            _telegraphRenderer = ring.GetComponent<Renderer>();
            _telegraphMat = CombatVfxPrimitives.CreateUrpTransparentMaterial(new Color(0.95f, 0.20f, 0.22f, 0.26f));
            _telegraphRenderer.sharedMaterial = _telegraphMat;
            _telegraphRenderer.enabled = false;

            _markHalo = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            _markHalo.name = "MarkHalo";
            CombatVfxPrimitives.DestroyCollider(_markHalo);
            _markHalo.transform.SetParent(transform, false);
            _markHalo.transform.localPosition = new Vector3(0f, markY, 0f);
            _markHalo.transform.localScale = Vector3.one * 0.32f;
            _markMat = CombatVfxPrimitives.CreateUrpColorMaterial(new Color(1.0f, 0.56f, 0.16f, 1f));
            _markHalo.GetComponent<Renderer>().sharedMaterial = _markMat;
            _markHalo.SetActive(false);
        }

        private static GameObject AddMeshPart(Transform parent, Mesh mesh, string name, Vector3 localPos, Vector3 scale, Material mat)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = scale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            return go;
        }

        private static GameObject AddPart(Transform parent, PrimitiveType shape, string name, Vector3 localPos, Vector3 scale, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(shape);
            go.name = name;
            CombatVfxPrimitives.DestroyCollider(go);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = mat;
            return go;
        }

        public bool ApplyDamage(int damage, float toughnessDamage, bool interruptGoldTelegraph)
        {
            if (!IsAlive) return false;
            _currentHp = Mathf.Max(0, _currentHp - Mathf.Max(0, damage));
            _hitFlashRemaining = HitFlashDuration;

            bool broke = false;
            if (interruptGoldTelegraph && _state == BossCombatState.GoldChargeTelegraph)
            {
                EnterBreak(BossBreakKind.OverloadBreak, 4.0f);
                broke = true;
            }
            else if (_state != BossCombatState.Broken && toughnessDamage > 0f)
            {
                _currentToughness = Mathf.Max(0f, _currentToughness - toughnessDamage);
                if (_currentToughness <= 0.01f)
                {
                    EnterBreak(BossBreakKind.Stagger, 2.0f);
                    broke = true;
                }
            }

            if (_currentHp <= 0)
            {
                _state = BossCombatState.Defeated;
                _hitDeformActive = false;
                _currentHitDeformValue = 0f;
                if (_telegraphRenderer != null) _telegraphRenderer.enabled = false;
                UpdateMarkVisual(0);
                CombatVfxPrimitives.SpawnExpandingRing(transform.position + Vector3.up * 0.4f, _baseColor, 0.4f, 3.6f, 0.32f);
                Defeated?.Invoke(this);
                gameObject.SetActive(false);
            }
            else
            {
                TriggerHitDeform(toughnessDamage, broke);
                UpdateBodyColor();
                if (_kind == IslandEnemyKind.RuinElite && !_phase2Triggered && _currentHp <= _maxHp / 2 && _state != BossCombatState.Broken)
                {
                    _phase2Triggered = true;
                    SetState(BossCombatState.GoldChargeTelegraph, 2.8f, 9.5f);
                    ElitePhase2Triggered?.Invoke(this);
                }
            }

            return broke;
        }

        public void PauseVisualForHitstop(float unscaledSeconds)
            => _hitstopRemaining = Mathf.Max(_hitstopRemaining, unscaledSeconds);

        public void UpdateMarkVisual(int activeStacks)
        {
            if (_markHalo == null) return;
            _markHalo.SetActive(activeStacks > 0 && IsAlive);
            if (activeStacks > 0)
            {
                float s = 0.25f + Mathf.Min(10, activeStacks) * 0.04f;
                _markHalo.transform.localScale = Vector3.one * s;
            }
        }

        public void ApplyPull(Vector3 pullCenter, float maxPullMeters)
        {
            if (!IsAlive || _kind == IslandEnemyKind.RuinElite) return;
            Vector3 toCenter = pullCenter - transform.position;
            toCenter.y = 0f;
            float dist = toCenter.magnitude;
            if (dist < 0.8f) return;
            float step = Mathf.Min(maxPullMeters, dist - 0.7f);
            transform.position += toCenter.normalized * step;
        }

        public void ApplySlow(float durationSeconds) => _slowRemaining = Mathf.Max(_slowRemaining, durationSeconds);

        private void Update()
        {
            if (!IsAlive) return;
            if (_encounter != null && _encounter.IsInputPausedForUi) return;
            if (_hitFlashRemaining > 0f) _hitFlashRemaining = Mathf.Max(0f, _hitFlashRemaining - Time.unscaledDeltaTime);
            if (_hitstopRemaining > 0f)
            {
                _hitstopRemaining = Mathf.Max(0f, _hitstopRemaining - Time.unscaledDeltaTime);
                UpdateBodyColor();
                return;
            }

            float dt = Time.deltaTime;
            if (_slowRemaining > 0f) _slowRemaining = Mathf.Max(0f, _slowRemaining - dt);
            TickAi(dt);
            AnimateVisualSilhouette();
            TickHitDeform(dt);
            UpdateBodyColor();
        }

        private void AnimateVisualSilhouette()
        {
            if (_visualRoot == null) return;
            float t = Time.time + _entityId * 0.61f;
            if (_kind == IslandEnemyKind.Slime404)
            {
                float bounce = Mathf.Abs(Mathf.Sin(t * 3.8f));
                _visualRoot.localPosition = new Vector3(0f, bounce * 0.14f, 0f);
                _visualRoot.localScale = new Vector3(1f + (1f - bounce) * 0.10f, 0.92f + bounce * 0.14f, 1f + (1f - bounce) * 0.10f);
                if (_contactShadow != null)
                {
                    float d = _contactShadowBaseDiameter * (1f - bounce * 0.10f);
                    _contactShadow.localScale = new Vector3(d, d, 1f);
                }
            }
            else if (_kind == IslandEnemyKind.DriftDrone)
            {
                _visualRoot.localPosition = new Vector3(0f, Mathf.Sin(t * 2.6f) * 0.22f, 0f);
            }
            else
            {
                _visualRoot.localPosition = new Vector3(0f, Mathf.Sin(t * 1.8f) * 0.10f, 0f);
            }

            if (_player != null)
            {
                Vector3 toP = _player.position - transform.position;
                toP.y = 0f;
                if (toP.sqrMagnitude > 0.05f) _visualRoot.rotation = Quaternion.LookRotation(toP.normalized, Vector3.up);
            }
        }

        private void TriggerHitDeform(float toughnessDamage, bool broke)
        {
            Vector3 worldPush = _player != null
                ? (transform.position - _player.position)
                : (_visualRoot != null ? -_visualRoot.forward : Vector3.back);
            worldPush.y = 0f;
            worldPush = worldPush.sqrMagnitude > 0.0001f ? worldPush.normalized : Vector3.back;

            Vector3 localPush = _visualRoot != null ? _visualRoot.InverseTransformDirection(worldPush) : worldPush;
            localPush.y = 0f;
            _hitDeformLocalDir = localPush.sqrMagnitude > 0.0001f ? localPush.normalized : Vector3.back;

            float tierStrength = (toughnessDamage >= 18f || broke) ? 1.18f : (toughnessDamage >= 12f ? 0.92f : 0.68f);
            float kindScale = _kind == IslandEnemyKind.Slime404 ? 1.15f : (_kind == IslandEnemyKind.DriftDrone ? 0.95f : 0.74f);
            _hitDeformAmplitude = tierStrength * kindScale;
            _hitDeformElapsed = 0f;
            _hitDeformActive = true;
            ApplyHitDeformVisual();
        }

        private void TickHitDeform(float dt)
        {
            if (!_hitDeformActive) return;
            _hitDeformElapsed += dt;
            if (_hitDeformElapsed >= HitDeformDuration)
            {
                _hitDeformActive = false;
                _currentHitDeformValue = 0f;
                if (_hitDeformPivot != null)
                {
                    _hitDeformPivot.localPosition = _hitDeformBaseLocalPos;
                    _hitDeformPivot.localRotation = Quaternion.identity;
                    _hitDeformPivot.localScale = Vector3.one;
                }
                return;
            }

            ApplyHitDeformVisual();
        }

        private void ApplyHitDeformVisual()
        {
            if (_hitDeformPivot == null) return;
            float u = Mathf.Clamp01(_hitDeformElapsed / HitDeformDuration);
            float env = (1f - u) * (1f - u);
            float response = Mathf.Cos(u * Mathf.PI * 1.65f) * env;
            float deform = response * _hitDeformAmplitude;
            _currentHitDeformValue = deform;

            float alongX = _hitDeformLocalDir.x * _hitDeformLocalDir.x;
            float alongZ = _hitDeformLocalDir.z * _hitDeformLocalDir.z;
            float compress = 1f - 0.28f * deform;
            float expand = 1f + 0.16f * deform;
            float sx = Mathf.Clamp(Mathf.Lerp(expand, compress, alongX), 0.58f, 1.42f);
            float sz = Mathf.Clamp(Mathf.Lerp(expand, compress, alongZ), 0.58f, 1.42f);
            float sy = Mathf.Clamp(1f + 0.18f * deform, 0.72f, 1.38f);
            _hitDeformPivot.localScale = new Vector3(sx, sy, sz);

            Vector3 leanAxis = Vector3.Cross(Vector3.up, _hitDeformLocalDir);
            _hitDeformPivot.localRotation = leanAxis.sqrMagnitude > 0.0001f
                ? Quaternion.AngleAxis(deform * 20f, leanAxis.normalized)
                : Quaternion.identity;
            _hitDeformPivot.localPosition = _hitDeformBaseLocalPos + _hitDeformLocalDir * (deform * 0.14f);
        }

        private void TickAi(float dt)
        {
            if (_player == null) return;
            float distToPlayer = CombatTargetRegistry.FlatDistance(transform.position, _player.position);
            float verticalDelta = Mathf.Abs(transform.position.y - _player.position.y);
            bool isRanged = _kind == IslandEnemyKind.DriftDrone;
            float maxAggroVertical = isRanged ? 6.5f : 2.6f;

            if (_state == BossCombatState.IdleMove)
            {
                if (distToPlayer > _aggroRadius || verticalDelta > maxAggroVertical) return;
                if (isRanged && !HasClearLineOfSightToPlayer()) return;
            }

            _stateTimer += dt;
            if (_state == BossCombatState.Broken)
            {
                if (_stateTimer >= _stateDuration)
                {
                    _breakKind = BossBreakKind.None;
                    _currentToughness = _maxToughness;
                    SetState(BossCombatState.IdleMove, 1.2f);
                }

                return;
            }

            if (_state == BossCombatState.IdleMove)
            {
                Vector3 toPlayer = _player.position - transform.position;
                toPlayer.y = 0f;
                float speed = _slowRemaining > 0f ? _moveSpeed * 0.55f : _moveSpeed;
                float stopDist = isRanged ? 7.5f : 2.1f;
                if (toPlayer.magnitude > stopDist)
                {
                    Vector3 next = transform.position + toPlayer.normalized * (speed * dt);
                    if (CombatTargetRegistry.FlatDistance(next, _homePosition) <= 18f) transform.position = next;
                }

                bool verticalOk = verticalDelta <= maxAggroVertical;
                bool losOk = !isRanged || HasClearLineOfSightToPlayer();
                if (_stateTimer >= _stateDuration && distToPlayer <= _attackRange + 1.5f && verticalOk && losOk)
                {
                    // Ruins Elite opens with a 2.8s Gold Charge on its first attack so players naturally
                    // encounter their first E -> R interrupt opportunity before climbing to Summit Boss.
                    bool eliteGold = _kind == IslandEnemyKind.RuinElite && (_patternIndex++ % 2 == 0);
                    if (eliteGold)
                    {
                        SetState(BossCombatState.GoldChargeTelegraph, 2.8f, 9.5f);
                        ElitePhase2Triggered?.Invoke(this);
                    }
                    else
                    {
                        SetState(BossCombatState.RedSlamTelegraph, isRanged ? 0.9f : 0.75f, _attackRadius);
                    }
                }
            }
            else if (_state == BossCombatState.RedSlamTelegraph || _state == BossCombatState.GoldChargeTelegraph)
            {
                if (_telegraphRenderer != null && isRanged)
                {
                    _telegraphRenderer.transform.position = _telegraphWorldCenter + Vector3.up * 0.04f;
                }

                if (_stateTimer >= _stateDuration)
                {
                    bool isGold = _state == BossCombatState.GoldChargeTelegraph;
                    float radius = isGold ? 9.5f : _attackRadius;
                    Vector3 impactCenter = isRanged ? _telegraphWorldCenter : transform.position;
                    int dmg = isGold ? 190 : _attackDamage;
                    CombatVfxPrimitives.SpawnExpandingRing(
                        impactCenter + Vector3.up * 0.15f,
                        isGold ? BossVisualPresenter.GoldAlertColor : BossVisualPresenter.RedAlertColor,
                        0.5f, radius * 2f, 0.30f);
                    if (_encounter != null) _encounter.ResolveEnemyHazard(++_nextAttackId, impactCenter, radius, isGold, dmg);
                    SetState(BossCombatState.IdleMove, _kind == IslandEnemyKind.RuinElite ? 1.7f : 1.5f);
                }
            }
        }

        private bool HasClearLineOfSightToPlayer()
        {
            if (_player == null) return false;
            Vector3 origin = transform.position + Vector3.up * 1.4f;
            Vector3 target = _player.position + Vector3.up * 1.1f;
            Vector3 delta = target - origin;
            float dist = delta.magnitude;
            if (dist < 0.2f) return true;

            RaycastHit[] hits = Physics.RaycastAll(origin, delta / dist, dist, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < hits.Length; i++)
            {
                Transform t = hits[i].transform;
                if (t == null || t == transform || t.IsChildOf(transform)) continue;
                if (t == _player || t.IsChildOf(_player)) continue;
                return false;
            }

            return true;
        }

        private void EnterBreak(BossBreakKind kind, float duration)
        {
            _breakKind = kind;
            _currentToughness = 0f;
            SetState(BossCombatState.Broken, duration);
        }

        private void SetState(BossCombatState next, float duration, float telegraphRadius = 0f)
        {
            _state = next;
            _stateTimer = 0f;
            _stateDuration = Mathf.Max(0.1f, duration);
            if (_telegraphRenderer == null) return;

            bool show = next == BossCombatState.RedSlamTelegraph || next == BossCombatState.GoldChargeTelegraph;
            _telegraphRenderer.enabled = show;
            if (show)
            {
                float r = Mathf.Max(1.5f, telegraphRadius);
                _telegraphRenderer.transform.localScale = new Vector3(r * 2f, 0.02f, r * 2f);
                if (_kind == IslandEnemyKind.DriftDrone && _player != null)
                {
                    _telegraphWorldCenter = _player.position;
                    _telegraphRenderer.transform.position = _telegraphWorldCenter + Vector3.up * 0.04f;
                }
                else
                {
                    _telegraphWorldCenter = transform.position;
                    _telegraphRenderer.transform.localPosition = new Vector3(0f, 0.04f, 0f);
                }
                Color c = next == BossCombatState.GoldChargeTelegraph
                    ? new Color(1.0f, 0.80f, 0.12f, 0.24f)
                    : new Color(0.95f, 0.20f, 0.22f, 0.26f);
                SetMatColor(_telegraphMat, c);
            }
        }

        private void UpdateBodyColor()
        {
            if (_bodyMat == null) return;
            Color c = _baseColor;
            if (_state == BossCombatState.GoldChargeTelegraph) c = new Color(0.85f, 0.56f, 0.10f, 1f);
            else if (_state == BossCombatState.Broken) c = _breakKind == BossBreakKind.OverloadBreak ? BossVisualPresenter.BrokenColor : BossVisualPresenter.StaggerColor;
            c.a = _kind == IslandEnemyKind.Slime404 ? 0.86f : 1f;

            float flashAmt = _hitFlashRemaining > 0f ? Mathf.Clamp01(_hitFlashRemaining / HitFlashDuration) * 0.78f : 0f;
            if (_bodyMat.HasProperty(CombatVfxPrimitives.FlashAmountPropId))
            {
                SetMatColor(_bodyMat, c);
                _bodyMat.SetFloat(CombatVfxPrimitives.FlashAmountPropId, flashAmt);
            }
            else
            {
                SetMatColor(_bodyMat, Color.Lerp(c, Color.white, flashAmt));
            }
        }

        private static void SetMatColor(Material mat, Color color)
        {
            if (mat == null) return;
            if (mat.HasProperty(CombatVfxPrimitives.BaseColorPropId)) mat.SetColor(CombatVfxPrimitives.BaseColorPropId, color);
            else mat.color = color;
        }

        private void OnDestroy()
        {
            if (_bodyMat != null) Destroy(_bodyMat);
            if (_accentMat != null) Destroy(_accentMat);
            if (_telegraphMat != null) Destroy(_telegraphMat);
            if (_contactShadowMat != null) Destroy(_contactShadowMat);
            if (_markMat != null) Destroy(_markMat);
        }
    }
}

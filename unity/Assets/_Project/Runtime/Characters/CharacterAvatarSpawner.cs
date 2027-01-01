using System;
using System.Collections.Generic;
using UnityEngine;

namespace ContextIsles.Runtime.Characters
{
    public sealed class CharacterAvatarSpawner : MonoBehaviour
    {
        public const string LocalOverridesAssetPath = "Assets/AssetsRestricted/CommunityNC/LocalCharacterOverrides.asset";
        public const string RuntimeLocalBuildOverridesResourceName = "LocalCharacterOverrides";

        [SerializeField] private CharacterBaseSO _characterData;
        [SerializeField] private Transform _modelAnchor;
        [SerializeField] private bool _autoNormalizeHeight = true;
        [SerializeField] private bool _spawnOnAwake = true;

        private readonly List<Material> _ownedRuntimeMaterials = new List<Material>();
        private GameObject _spawnedInstance;

        public CharacterBaseSO CharacterData => _characterData;
        public GameObject SpawnedInstance => _spawnedInstance;
        public RuntimeAnimatorController ResolvedLocomotionController { get; private set; }
        public bool IsUsingLocalOverride { get; private set; }

        public event Action<GameObject, RuntimeAnimatorController> VisualSpawned;

#if UNITY_EDITOR
        public void ConfigureForEditor(CharacterBaseSO characterData, Transform modelAnchor = null, bool autoNormalizeHeight = true)
        {
            _characterData = characterData;
            _modelAnchor = modelAnchor;
            _autoNormalizeHeight = autoNormalizeHeight;
        }
#endif

        private void Awake()
        {
            if (_spawnOnAwake)
            {
                RespawnVisual();
            }
        }

        private void OnDestroy()
        {
            ClearCurrentVisual();
        }

        public void SetCharacterAndRespawn(CharacterBaseSO newCharacterData, CharacterOverrideRegistrySO explicitOverrides = null)
        {
            _characterData = newCharacterData;
            RespawnVisual(explicitOverrides);
        }

        public void RespawnVisual(CharacterOverrideRegistrySO explicitOverrides = null)
        {
            ClearCurrentVisual();
            ResolvedLocomotionController = null;
            IsUsingLocalOverride = false;

            if (_characterData == null)
            {
                return;
            }

            CharacterOverrideRegistrySO overrides = explicitOverrides;
            if (overrides == null)
            {
#if UNITY_EDITOR
                overrides = UnityEditor.AssetDatabase.LoadAssetAtPath<CharacterOverrideRegistrySO>(LocalOverridesAssetPath);
#else
                // Public standalone builds never contain this resource, so it cleanly returns null.
                // Local dev builds temporarily inject it from gitignored AssetsRestricted/ during build only.
                overrides = Resources.Load<CharacterOverrideRegistrySO>(RuntimeLocalBuildOverridesResourceName);
#endif
            }

            Transform parent = _modelAnchor != null ? _modelAnchor : transform;
            GameObject overridePrefab = overrides != null ? overrides.FindModelPrefab(_characterData.CharacterId) : null;
            GameObject prefab = CharacterVisualResolver.ResolveModelPrefab(_characterData, overrides);
            IsUsingLocalOverride = overridePrefab != null && ReferenceEquals(prefab, overridePrefab);
            ResolvedLocomotionController = overrides != null ? overrides.DefaultLocomotionController : null;

            if (prefab != null)
            {
                _spawnedInstance = Instantiate(prefab, parent, false);
                _spawnedInstance.name = _characterData.CharacterId + "_Model";
                _spawnedInstance.transform.localPosition = Vector3.zero;
                _spawnedInstance.transform.localRotation = Quaternion.identity;

                if (_autoNormalizeHeight)
                {
                    NormalizeInstanceToHeight(_spawnedInstance, _characterData.TargetHeightMeters);
                }
            }
            else
            {
                _spawnedInstance = CreateCalibratedPlaceholder(
                    parent,
                    _characterData.CharacterId,
                    _characterData.TargetHeightMeters,
                    _characterData.PlaceholderColor);
            }

            WebGLCharacterShaderShim.ApplyIfNeeded(_spawnedInstance, _ownedRuntimeMaterials);
            LogVisualDiagnostics();
            CharacterExpressionController expression = GetComponent<CharacterExpressionController>();
            if (expression != null)
            {
                expression.BindAvatar(_spawnedInstance, _characterData.CharacterId);
                bool isDeepSeek = string.Equals(
                    _characterData.CharacterId,
                    ContextIsles.Domain.Combat.CharacterIds.DeepSeek,
                    StringComparison.Ordinal);
                expression.SetWhaleTailFlare(isDeepSeek);
            }

            VisualSpawned?.Invoke(_spawnedInstance, ResolvedLocomotionController);
        }

        public static void NormalizeInstanceToHeight(GameObject instance, float targetHeightMeters)
            => CharacterVisualMetrics.NormalizeInstanceToHeight(instance, targetHeightMeters);

        public static bool TryMeasureExactMeshVerticalSpan(GameObject root, out float minY, out float maxY)
            => CharacterVisualMetrics.TryMeasureExactMeshVerticalSpan(root, out minY, out maxY);

        public static bool TryMeasureBounds(GameObject root, out Bounds bounds)
            => CharacterVisualMetrics.TryMeasureBounds(root, out bounds);

        private void ClearCurrentVisual()
        {
            if (_spawnedInstance != null)
            {
                DestroySafe(_spawnedInstance);
                _spawnedInstance = null;
            }

            for (int i = 0; i < _ownedRuntimeMaterials.Count; i++)
            {
                if (_ownedRuntimeMaterials[i] != null)
                {
                    DestroySafe(_ownedRuntimeMaterials[i]);
                }
            }

            _ownedRuntimeMaterials.Clear();
        }

        private void LogVisualDiagnostics()
        {
            if (_spawnedInstance == null || _characterData == null)
            {
                return;
            }

            bool hasVrm10 = false;
            int springJointCount = 0;
            Component[] allComponents = _spawnedInstance.GetComponentsInChildren<Component>(true);
            for (int i = 0; i < allComponents.Length; i++)
            {
                Component c = allComponents[i];
                if (c == null)
                {
                    continue;
                }

                string typeName = c.GetType().Name;
                if (typeName == "Vrm10Instance")
                {
                    hasVrm10 = true;
                }
                else if (typeName == "VRM10SpringBoneJoint")
                {
                    springJointCount++;
                }
            }

            Animator animator = _spawnedInstance.GetComponentInChildren<Animator>(true);
            bool animatorHuman = animator != null && animator.isHuman;

            HashSet<string> shaders = new HashSet<string>();
            Renderer[] renderers = _spawnedInstance.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                Material[] mats = renderers[i].sharedMaterials;
                if (mats == null)
                {
                    continue;
                }

                for (int m = 0; m < mats.Length; m++)
                {
                    if (mats[m] == null)
                    {
                        shaders.Add("<NULL_MATERIAL>");
                    }
                    else if (mats[m].shader == null)
                    {
                        shaders.Add("<NULL_SHADER>");
                    }
                    else
                    {
                        shaders.Add(mats[m].shader.name);
                    }
                }
            }

            string source = IsUsingLocalOverride ? "LocalOverride" : "Placeholder";
            string controllerName = ResolvedLocomotionController != null ? ResolvedLocomotionController.name : "NONE";
            Debug.Log(
                $"[ContextIsles Visual] Character='{_characterData.CharacterId}' Source='{source}' " +
                $"Model='{_spawnedInstance.name}' HasVrm10={hasVrm10} SpringJoints={springJointCount} " +
                $"AnimatorHuman={animatorHuman} Controller='{controllerName}' " +
                $"Shaders=[{string.Join(", ", shaders)}]");
        }

        private GameObject CreateCalibratedPlaceholder(Transform parent, string id, float height, Color color)
        {
            GameObject root = new GameObject(id + "_Placeholder");
            root.transform.SetParent(parent, false);

            GameObject body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            body.name = "Body";
            body.transform.SetParent(root.transform, false);
            Collider bodyCollider = body.GetComponent<Collider>();
            if (bodyCollider != null)
            {
                DestroySafe(bodyCollider);
            }

            float bodyHeight = Mathf.Max(0.5f, height);
            body.transform.localScale = new Vector3(0.38f, bodyHeight * 0.5f, 0.38f);
            body.transform.localPosition = new Vector3(0f, bodyHeight * 0.5f, 0f);

            Renderer bodyRenderer = body.GetComponent<Renderer>();
            if (bodyRenderer != null)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
                if (shader != null)
                {
                    Material mat = new Material(shader) { color = color };
                    _ownedRuntimeMaterials.Add(mat);
                    bodyRenderer.sharedMaterial = mat;
                }
            }

            GameObject visor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            visor.name = "ForwardVisor";
            visor.transform.SetParent(root.transform, false);
            Collider visorCollider = visor.GetComponent<Collider>();
            if (visorCollider != null)
            {
                DestroySafe(visorCollider);
            }

            visor.transform.localScale = new Vector3(0.24f, 0.08f, 0.14f);
            visor.transform.localPosition = new Vector3(0f, bodyHeight * 0.84f, 0.18f);

            Renderer visorRenderer = visor.GetComponent<Renderer>();
            if (visorRenderer != null)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
                if (shader != null)
                {
                    Material visorMat = new Material(shader) { color = new Color(0.18f, 0.22f, 0.28f, 1f) };
                    _ownedRuntimeMaterials.Add(visorMat);
                    visorRenderer.sharedMaterial = visorMat;
                }
            }

            return root;
        }

        private static void DestroySafe(UnityEngine.Object obj)
        {
            if (Application.isPlaying)
            {
                Destroy(obj);
            }
            else
            {
                DestroyImmediate(obj);
            }
        }
    }
}

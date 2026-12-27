using System;
using System.Collections.Generic;
using UnityEngine;

namespace ContextIsles.Runtime.Characters
{
    /// <summary>
    /// Pure resolution helper allowing public scenes to fall back cleanly to placeholder visuals
    /// whenever local restricted overrides are absent (e.g., on a clean Git clone).
    /// </summary>
    public static class CharacterVisualResolver
    {
        public static GameObject ResolveModelPrefab(
            CharacterBaseSO baseData,
            CharacterOverrideRegistrySO optionalOverrides)
        {
            if (baseData == null)
            {
                return null;
            }

            if (optionalOverrides != null)
            {
                GameObject overridePrefab = optionalOverrides.FindModelPrefab(baseData.CharacterId);
                if (overridePrefab != null)
                {
                    return overridePrefab;
                }
            }

            return baseData.PlaceholderPrefab;
        }
    }

    public sealed class CharacterAvatarSpawner : MonoBehaviour
    {
        public const string LocalOverridesAssetPath = "Assets/AssetsRestricted/CommunityNC/LocalCharacterOverrides.asset";
        public const string RuntimeLocalBuildOverridesResourceName = "LocalCharacterOverrides";

        [SerializeField] private CharacterBaseSO _characterData;
        [SerializeField] private Transform _modelAnchor;
        [SerializeField] private bool _autoNormalizeHeight = true;
        [SerializeField] private bool _spawnOnAwake = true;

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

            LogVisualDiagnostics();
            VisualSpawned?.Invoke(_spawnedInstance, ResolvedLocomotionController);
        }

        private void ClearCurrentVisual()
        {
            if (_spawnedInstance == null)
            {
                return;
            }

            if (Application.isPlaying)
            {
                Destroy(_spawnedInstance);
            }
            else
            {
                DestroyImmediate(_spawnedInstance);
            }

            _spawnedInstance = null;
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

        public static void NormalizeInstanceToHeight(GameObject instance, float targetHeightMeters)
        {
            if (instance == null || targetHeightMeters <= 0.05f)
            {
                return;
            }

            float minY;
            float maxY;
            bool measured = TryMeasureExactMeshVerticalSpan(instance, out minY, out maxY);
            if (!measured)
            {
                if (!TryMeasureBounds(instance, out Bounds fallbackBounds))
                {
                    return;
                }

                minY = fallbackBounds.min.y;
                maxY = fallbackBounds.max.y;
            }

            float rootY = instance.transform.position.y;
            float rawSoleOffset = minY - rootY;
            float currentHeight = maxY - minY;
            float ratio = 1f;
            if (currentHeight > 0.05f)
            {
                ratio = targetHeightMeters / currentHeight;
                if (Mathf.Abs(ratio - 1f) > 0.005f)
                {
                    instance.transform.localScale *= ratio;
                }
                else
                {
                    ratio = 1f;
                }
            }

            // Align the true mesh sole to parent anchor Y without inflated SkinnedMeshRenderer AABB padding.
            instance.transform.localPosition += new Vector3(0f, -rawSoleOffset * ratio, 0f);
        }

        /// <summary>
        /// Samples actual skinned/static mesh vertices in world space to avoid padded AABB bounds
        /// that otherwise cause VRM avatars to hover ~10-15cm above the ground.
        /// </summary>
        public static bool TryMeasureExactMeshVerticalSpan(GameObject root, out float minY, out float maxY)
        {
            minY = float.PositiveInfinity;
            maxY = float.NegativeInfinity;
            bool foundVertex = false;

            if (root == null)
            {
                return false;
            }

            SkinnedMeshRenderer[] skinnedRenderers = root.GetComponentsInChildren<SkinnedMeshRenderer>(false);
            if (skinnedRenderers != null && skinnedRenderers.Length > 0)
            {
                Mesh baked = new Mesh();
                try
                {
                    for (int i = 0; i < skinnedRenderers.Length; i++)
                    {
                        SkinnedMeshRenderer smr = skinnedRenderers[i];
                        if (smr == null || !smr.enabled || smr.sharedMesh == null)
                        {
                            continue;
                        }

                        baked.Clear();
                        smr.BakeMesh(baked, true);
                        Vector3[] vertices = baked.vertices;
                        if (vertices == null || vertices.Length == 0)
                        {
                            continue;
                        }

                        Transform tr = smr.transform;
                        Vector3 pos = tr.position;
                        Quaternion rot = tr.rotation;
                        for (int v = 0; v < vertices.Length; v++)
                        {
                            float y = (pos + rot * vertices[v]).y;
                            if (y < minY) minY = y;
                            if (y > maxY) maxY = y;
                        }

                        foundVertex = true;
                    }
                }
                finally
                {
                    if (Application.isPlaying)
                    {
                        Destroy(baked);
                    }
                    else
                    {
                        DestroyImmediate(baked);
                    }
                }
            }

            MeshFilter[] meshFilters = root.GetComponentsInChildren<MeshFilter>(false);
            if (meshFilters != null && meshFilters.Length > 0)
            {
                for (int i = 0; i < meshFilters.Length; i++)
                {
                    MeshFilter mf = meshFilters[i];
                    if (mf == null || mf.sharedMesh == null)
                    {
                        continue;
                    }

                    MeshRenderer mr = mf.GetComponent<MeshRenderer>();
                    if (mr == null || !mr.enabled)
                    {
                        continue;
                    }

                    Vector3[] vertices = mf.sharedMesh.vertices;
                    if (vertices == null || vertices.Length == 0)
                    {
                        continue;
                    }

                    Transform tr = mf.transform;
                    for (int v = 0; v < vertices.Length; v++)
                    {
                        float y = tr.TransformPoint(vertices[v]).y;
                        if (y < minY) minY = y;
                        if (y > maxY) maxY = y;
                    }

                    foundVertex = true;
                }
            }

            return foundVertex && maxY > minY;
        }

        public static bool TryMeasureBounds(GameObject root, out Bounds bounds)
        {
            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
            if (renderers == null || renderers.Length == 0)
            {
                bounds = default;
                return false;
            }

            bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++)
            {
                bounds.Encapsulate(renderers[i].bounds);
            }

            return true;
        }

        private static GameObject CreateCalibratedPlaceholder(Transform parent, string id, float height, Color color)
        {
            GameObject root = new GameObject(id + "_Placeholder");
            root.transform.SetParent(parent, false);

            GameObject body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            body.name = "Body";
            body.transform.SetParent(root.transform, false);
            Collider bodyCollider = body.GetComponent<Collider>();
            if (bodyCollider != null)
            {
                if (Application.isPlaying)
                {
                    Destroy(bodyCollider);
                }
                else
                {
                    DestroyImmediate(bodyCollider);
                }
            }

            // Default Unity capsule height is 2.0m. Scale uniformly vertically to match exact target height.
            float bodyHeight = Mathf.Max(0.5f, height);
            body.transform.localScale = new Vector3(0.38f, bodyHeight * 0.5f, 0.38f);
            body.transform.localPosition = new Vector3(0f, bodyHeight * 0.5f, 0f);

            Renderer bodyRenderer = body.GetComponent<Renderer>();
            if (bodyRenderer != null)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Lit");
                if (shader == null)
                {
                    shader = Shader.Find("Standard");
                }

                if (shader != null)
                {
                    Material mat = new Material(shader) { color = color };
                    bodyRenderer.sharedMaterial = mat;
                }
            }

            // Forward (+Z) visor marker to confirm character facing in calibration scene.
            GameObject visor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            visor.name = "ForwardVisor";
            visor.transform.SetParent(root.transform, false);
            Collider visorCollider = visor.GetComponent<Collider>();
            if (visorCollider != null)
            {
                if (Application.isPlaying)
                {
                    Destroy(visorCollider);
                }
                else
                {
                    DestroyImmediate(visorCollider);
                }
            }

            visor.transform.localScale = new Vector3(0.24f, 0.08f, 0.14f);
            visor.transform.localPosition = new Vector3(0f, bodyHeight * 0.84f, 0.18f);

            return root;
        }
    }
}

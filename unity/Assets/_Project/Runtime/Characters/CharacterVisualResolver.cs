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

        [SerializeField] private CharacterBaseSO _characterData;
        [SerializeField] private Transform _modelAnchor;
        [SerializeField] private bool _autoNormalizeHeight = true;
        [SerializeField] private bool _spawnOnAwake = true;

        private GameObject _spawnedInstance;

        public CharacterBaseSO CharacterData => _characterData;
        public GameObject SpawnedInstance => _spawnedInstance;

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
            if (_characterData == null)
            {
                return;
            }

            CharacterOverrideRegistrySO overrides = explicitOverrides;
#if UNITY_EDITOR
            if (overrides == null)
            {
                overrides = UnityEditor.AssetDatabase.LoadAssetAtPath<CharacterOverrideRegistrySO>(LocalOverridesAssetPath);
            }
#endif

            Transform parent = _modelAnchor != null ? _modelAnchor : transform;
            GameObject prefab = CharacterVisualResolver.ResolveModelPrefab(_characterData, overrides);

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
                _spawnedInstance = CreateCalibratedPlaceholder(parent, _characterData.CharacterId, _characterData.TargetHeightMeters, _characterData.PlaceholderColor);
            }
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

        public static void NormalizeInstanceToHeight(GameObject instance, float targetHeightMeters)
        {
            if (instance == null || targetHeightMeters <= 0.05f)
            {
                return;
            }

            if (!TryMeasureBounds(instance, out Bounds bounds))
            {
                return;
            }

            float currentHeight = bounds.size.y;
            if (currentHeight > 0.05f)
            {
                float ratio = targetHeightMeters / currentHeight;
                if (Mathf.Abs(ratio - 1f) > 0.01f)
                {
                    instance.transform.localScale *= ratio;
                }
            }

            if (TryMeasureBounds(instance, out Bounds updatedBounds))
            {
                float footOffset = instance.transform.position.y - updatedBounds.min.y;
                instance.transform.localPosition += new Vector3(0f, footOffset, 0f);
            }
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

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
}

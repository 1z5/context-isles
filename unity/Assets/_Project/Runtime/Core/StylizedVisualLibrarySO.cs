using UnityEngine;

namespace ContextIsles.Runtime.Core
{
    /// <summary>
    /// Public MIT stylized mesh & VFX shader library (M3.9) explicitly serialized into scenes
    /// so zero Resources/ auto-packing or AssetsRestricted references are ever needed.
    /// Runtime spawners read <see cref="Active"/> and gracefully fall back to primitives if null.
    /// </summary>
    [CreateAssetMenu(menuName = "ContextIsles/Stylized Visual Library", fileName = "M39StylizedVisualLibrary")]
    public sealed class StylizedVisualLibrarySO : ScriptableObject
    {
        public static StylizedVisualLibrarySO Active { get; set; }

        [Header("Hero VFX Meshes & Shaders")]
        [SerializeField] private Mesh _abyssalWhaleMesh;
        [SerializeField] private Mesh _slashArcMesh;
        [SerializeField] private Shader _abyssalWhaleShader;
        [SerializeField] private Shader _animeSlashShader;

        [Header("Stylized Enemy & Boss Meshes")]
        [SerializeField] private Mesh _slimeBodyMesh;
        [SerializeField] private Mesh _droneBodyMesh;
        [SerializeField] private Mesh _eliteBodyMesh;
        [SerializeField] private Mesh _bossCoreMesh;
        [SerializeField] private Mesh _bossRingMesh;
        [SerializeField] private Mesh _bossShardMesh;

        public Mesh AbyssalWhaleMesh => _abyssalWhaleMesh;
        public Mesh SlashArcMesh => _slashArcMesh;
        public Shader AbyssalWhaleShader => _abyssalWhaleShader;
        public Shader AnimeSlashShader => _animeSlashShader;
        public Mesh SlimeBodyMesh => _slimeBodyMesh;
        public Mesh DroneBodyMesh => _droneBodyMesh;
        public Mesh EliteBodyMesh => _eliteBodyMesh;
        public Mesh BossCoreMesh => _bossCoreMesh;
        public Mesh BossRingMesh => _bossRingMesh;
        public Mesh BossShardMesh => _bossShardMesh;

        private void OnEnable()
        {
            if (Active == null) Active = this;
        }

#if UNITY_EDITOR
        public void ConfigureForEditor(
            Mesh abyssalWhaleMesh,
            Mesh slashArcMesh,
            Shader abyssalWhaleShader,
            Shader animeSlashShader,
            Mesh slimeBodyMesh,
            Mesh droneBodyMesh,
            Mesh eliteBodyMesh,
            Mesh bossCoreMesh,
            Mesh bossRingMesh,
            Mesh bossShardMesh)
        {
            _abyssalWhaleMesh = abyssalWhaleMesh;
            _slashArcMesh = slashArcMesh;
            _abyssalWhaleShader = abyssalWhaleShader;
            _animeSlashShader = animeSlashShader;
            _slimeBodyMesh = slimeBodyMesh;
            _droneBodyMesh = droneBodyMesh;
            _eliteBodyMesh = eliteBodyMesh;
            _bossCoreMesh = bossCoreMesh;
            _bossRingMesh = bossRingMesh;
            _bossShardMesh = bossShardMesh;
        }
#endif
    }
}

using UnityEngine;

namespace ContextIsles.Runtime.World
{
    public enum WorldInteractableKind
    {
        TideAnchor = 0,
        CampPartnerNpc = 1,
        TowerModShrine = 2,
        ComputeShard = 3
    }

    /// <summary>
    /// Simple proximity interactable on MainIsland triggered by pressing F within InteractRadius.
    /// </summary>
    public sealed class IslandWorldInteractable : MonoBehaviour
    {
        [SerializeField] private WorldInteractableKind _kind;
        [SerializeField] private string _interactableId = string.Empty;
        [SerializeField] private string _promptLabel = "[F] 互动";
        [SerializeField] private float _interactRadius = 3.4f;

        public WorldInteractableKind Kind => _kind;
        public string InteractableId => _interactableId;
        public string PromptLabel => _promptLabel;
        public float InteractRadius => _interactRadius;
        public bool IsAvailable { get; set; } = true;

#if UNITY_EDITOR
        public void ConfigureForEditor(WorldInteractableKind kind, string id, string promptLabel, float radius = 3.4f)
        {
            _kind = kind;
            _interactableId = id;
            _promptLabel = promptLabel;
            _interactRadius = radius;
        }
#endif

        public void SetPromptLabel(string label) => _promptLabel = label;

        public bool IsPlayerInRange(Vector3 playerPos)
        {
            if (!IsAvailable || !gameObject.activeInHierarchy) return false;
            Vector3 delta = transform.position - playerPos;
            if (_kind == WorldInteractableKind.CampPartnerNpc)
            {
                float flatDist = new Vector2(delta.x, delta.z).magnitude;
                return flatDist <= _interactRadius && Mathf.Abs(delta.y) <= 2.8f;
            }

            delta.y *= 0.5f;
            return delta.magnitude <= _interactRadius;
        }
    }
}

using UnityEngine;

namespace ContextIsles.Runtime.Combat
{
    /// <summary>
    /// Marks a collider (or its children) as hard cover that blocks Boss line-of-sight blasts such as Gold Charge.
    /// Replaces fragile name-prefix matching with an explicit component contract.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CombatCover : MonoBehaviour
    {
    }
}

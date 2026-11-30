using UnityEngine;

namespace RoadOfTheOldKing.World
{
    // Low cover the hero can't push through but a thrown axe clears: its colliders stop bodies, never the axe's flight,
    // aim guide or Recall (AxeHitDetector). The hedge before the Tutorial's Recall stone uses it so the throw is always
    // made from a distance: thrown at melee range, the axe's flight back would go unseen.
    // Place it only where the art reads as low: a hedge, undergrowth, a low rubble line.
    [DisallowMultipleComponent]
    public sealed class ThrowOver : MonoBehaviour { }
}

#if TIDE_QA
using UnityEngine;

// Controller contacts occur during PlayerController.Move. A centre-distance
// estimate cannot distinguish the guard from a jamb or account for skin width.
public sealed class SentinelGateContact : MonoBehaviour
{
    internal CapsuleCollider Occupant { get; set; }
    internal bool Touched => frame==Time.frameCount;
    private int frame=-1;

    private void OnControllerColliderHit(ControllerColliderHit hit)
    {
        if (hit.collider==Occupant && Mathf.Abs(hit.normal.y)<.5f)
            frame=Time.frameCount;
    }
}
#endif

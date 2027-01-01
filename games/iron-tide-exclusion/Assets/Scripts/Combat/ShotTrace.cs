using UnityEngine;

/// <summary>Extra shootable volumes never block movement, a view test or a shot through a solid wall.</summary>
public static class ShotTrace
{
    public const int AppendageLayer = 10;
    public static bool Cast(Ray ray, float reach, out RaycastHit contact)
    {
        bool found = Physics.Raycast(ray, out contact, reach, PlayerController.QueryMask, QueryTriggerInteraction.Ignore);
        if (Physics.Raycast(ray,out var wing,found ? contact.distance : reach,1<<AppendageLayer,QueryTriggerInteraction.Collide))
        {
            contact=wing;
            return true;
        }
        return found;
    }
}

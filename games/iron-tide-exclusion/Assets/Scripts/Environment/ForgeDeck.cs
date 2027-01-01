using System;
using UnityEngine;

/// <summary>Authored foundry yard. Patrol and reserve positions use actor pivots.
/// Capture centres and supply cabinet anchors are floor points.</summary>
[DisallowMultipleComponent]
public sealed class ForgeDeck : MonoBehaviour
{
    [SerializeField] private Transform entry;
    [SerializeField] private Transform[] supplies;
    [SerializeField] private MareDeck.Patrol[] guards;
    [SerializeField] private Vector3[] reserves;
    [SerializeField] private Vector3[] zones;

    public Transform Entry => entry;
    public Transform[] Supplies => supplies;
    public MareDeck.Patrol[] Guards => guards;
    public Vector3[] Reserves => reserves;
    public Vector3[] Zones => zones;

    // ArtSource/Concepts/Forge.png is a rectilinear, 70-degree horizontal
    // gate view. Only diagnostics explicitly opting in use this lens.
    public static Vector3 ReferenceEye => new Vector3(0f, 1.65f, -24.5f);
    public static Quaternion ReferenceRotation => Quaternion.identity;
    public static float ReferenceVerticalFov(float aspect) =>
        Camera.HorizontalToVerticalFieldOfView(70f, aspect);

    public static void ConfigureReference(Camera camera, Vector3? eye = null,
        Quaternion? orientation = null, float horizontalFov = 70f)
    {
        if (!camera) throw new ArgumentNullException(nameof(camera));
        camera.transform.SetPositionAndRotation(eye ?? ReferenceEye, orientation ?? ReferenceRotation);
        camera.orthographic = false;
        camera.fieldOfView = Camera.HorizontalToVerticalFieldOfView(horizontalFov, camera.aspect);
        camera.farClipPlane = Mathf.Max(camera.farClipPlane, 120f);
    }

#if UNITY_EDITOR
    public void Author(Transform start, Transform[] lockers, MareDeck.Patrol[] patrols,
        Vector3[] reservePositions, Vector3[] captureCentres)
    {
        entry = start;
        supplies = lockers;
        guards = patrols;
        reserves = reservePositions;
        zones = captureCentres;
        ValidateDeck();
    }
#endif

    public void ValidateDeck()
    {
        if (!entry || supplies == null || supplies.Length != 2 || !supplies[0] || !supplies[1] ||
            guards == null || guards.Length != 8 || reserves == null || reserves.Length < 3 ||
            zones == null || zones.Length != 3)
            throw new InvalidOperationException("Incomplete Forge arena anchors");
        bool scout = false, guardian = false;
        foreach (var post in guards)
        {
            if (string.IsNullOrEmpty(post.id) || post.points == null || post.points.Length < 2)
                throw new InvalidOperationException("Incomplete Forge patrol");
            scout |= post.type == EnemyType.Scout;
            guardian |= post.type == EnemyType.Guardian;
        }
        if (!scout || !guardian) throw new InvalidOperationException("Unbalanced Forge patrols");
    }
}

using UnityEngine;

// Rigid fixture for the physics tests. Uses the same local optical and
// capacitor sockets as the authored model and does not depend on its import.
internal sealed class CryoSentryTestHead : ICryoHead, ICryoStandby
{
    public Transform Head { get; private set; }
    public Transform EyeFocus { get; private set; }
    public Transform Muzzle { get; private set; }
    public Transform WeakL { get; private set; }
    public Transform WeakR { get; private set; }
    public int Flashes { get; private set; }
    public int StandbyCount { get; private set; }
    public void PowerDown() => ++StandbyCount;
    public float Collapse { get; private set; }

    public void Bind(Transform model, float floorDistance)
    {
        Head = Joint(model, "Head", 0, -1.15f, 0);
        EyeFocus = Joint(Head, "Eye", 0, 0, .46f);
        Muzzle = Joint(Head, "Muzzle", .18f, -.21f, .47f);
        WeakL = Joint(Head, "Left", -.49f, -.04f, .05f);
        WeakR = Joint(Head, "Right", .49f, -.04f, .05f);
    }

    private static Transform Joint(Transform parent, string id, float x, float y, float z)
    {
        var item = new GameObject(id).transform;
        item.SetParent(parent, false);
        item.localPosition = new Vector3(x, y, z);
        return item;
    }

    public void Drive(Vector3 targetWorld, float alert01, float heat01, float impact01, float collapse01)
    {
        Collapse = collapse01;
        if (collapse01 == 0) Head.LookAt(targetWorld, Vector3.up);
    }

    public bool OnTarget(Vector3 point, float toleranceDeg) =>
        Collapse == 0 && Head && Vector3.Angle(Head.forward, point - Head.position) <= toleranceDeg;
    public void Discharge() => Flashes++;
}

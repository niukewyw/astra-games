using UnityEngine;

/// <summary>Two-sided valve warning above a steam lane. The cartridge supplies
/// every reading, including the immediate pressure drop on a pulse.</summary>
[DisallowMultipleComponent]
public sealed class TideManifold : MonoBehaviour
{
    private TideParts.Joint front, back, roller;
    private TideParts.Lamp windows;
    private float reading = -1f, turn = -1f;

    internal void Bind()
    {
        if (windows != null) return;
        var parts = new TideParts(transform, transform);
        front = parts.Movement("NeedleFront");
        back = parts.Movement("NeedleBack");
        roller = parts.Movement("ManifoldRoll", Vector3.zero, Vector3.right);
        WorkshopAnchor.Pin(parts.Node("ManifoldRoll"));
        windows = new TideParts.Lamp(parts.Node("Signal_Manifold").GetComponent<MeshRenderer>());
    }

    internal void Sample(float pressure, float steam, bool inhibited, float seconds)
    {
        float value = inhibited ? 0f : Mathf.Clamp01(pressure);
        // Following the real rising edge gives the warning its full duration.
        // Only the spring return has inertia. A zero-time reset comes from
        // binding the vent or inhibiting it and must settle immediately.
        float next = seconds > 0f ? Mathf.Max(value, reading - 4.8f * seconds) : value;
        if (reading != next)
        {
            reading = next;
            float angle = Mathf.Lerp(-120f, 120f, reading);
            front.Spin(angle);
            back.Spin(-angle);
        }
        float shutter = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.04f, .42f, reading));
        if (turn != shutter)
        {
            turn = shutter;
            roller.Spin(turn * 90f);
        }
        // Striped mechanical faces and needle travel remain legible without
        // distinguishing hues. The bank is steady, independent of framerate.
        if (inhibited)
            windows.Paint(new Color(.12f, 1.15f, .98f), new Color(.22f, .73f, .67f));
        else if (steam > 0f)
            windows.Paint(new Color(2.8f, .28f, .055f), new Color(.91f, .26f, .082f));
        else if (value > 0f)
            windows.Paint(new Color(1.1f, .61f, .08f) * (1f + value), new Color(1f, .61f, .11f));
        else
            windows.Paint(new Color(.042f, .071f, .078f), new Color(.11f, .17f, .18f));
    }
}

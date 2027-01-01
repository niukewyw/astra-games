using System;
using UnityEngine;

/// <summary>Read-only response to the two pressure latches and the induction
/// ring. Only the mounts are authored. The mission owns all persistent state.</summary>
[Serializable]
internal sealed class TidePlantDrive
{
    [SerializeField] private Transform wheel, west, east;
    private TideParts.Joint fan;
    private Bank inlet, outlet;
    private float angle, speed, target;
    private bool running;

    internal TidePlantDrive(Transform impeller, Transform a, Transform b)
    {
        wheel = impeller;
        west = a;
        east = b;
    }

    internal bool Valid => wheel && west && east && west != east;

    internal void Bind(Transform deck)
    {
        // The east unit faces inboard. Use the deck frame to compensate
        // for the imported FBX pivot basis and the wall's quarter turn.
        fan = new TideParts.Joint(wheel, deck, Vector3.zero, Vector3.left);
        WorkshopAnchor.Pin(wheel);
        inlet = new Bank(west);
        outlet = new Bank(east);
    }

    internal void SetStage(int mask, bool reducedMotion)
    {
        // A save is restored before the first live frame. Its indicators
        // start in their correct positions without replaying an unlock.
        bool snap = !running || reducedMotion;
        inlet.Set((mask & 1) != 0, snap);
        outlet.Set((mask & 2) != 0, snap);
        // The east bank takes the remaining load if the west is isolated.
        // Both locks released start the final purge until ring sync.
        target = mask == 7 ? 0f : mask == 3 ? 54f : mask == 2 ? 12f : mask == 1 ? 39f : 24f;
        if (snap) speed = reducedMotion ? Mathf.Min(9f, target) : target;
    }

    internal void Step(float seconds, bool reducedMotion)
    {
        if (seconds <= 0f) return;
        running = true;
        inlet.Step(seconds, reducedMotion);
        outlet.Step(seconds, reducedMotion);
        if (reducedMotion) speed = Mathf.Min(speed, 9f);
        float goal = reducedMotion ? Mathf.Min(9f, target) : target;
        if (speed == 0f && goal == 0f) return;
        // Integrate the ramp and the constant-speed remainder separately so
        // a slow frame cannot extend or shorten the coast to rest.
        const float acceleration = 18f;
        float ramp = Mathf.Min(seconds, Mathf.Abs(goal-speed) / acceleration);
        float next = Mathf.MoveTowards(speed, goal, acceleration * seconds);
        angle = Mathf.Repeat(angle + (speed + next)*.5f*ramp + next*(seconds-ramp), 360f);
        speed = next;
        fan.Spin(angle);
    }

    private sealed class Bank
    {
        private readonly TideParts.Joint vane;
        private readonly TideParts.Lamp windows;
        private float position, target;

        internal Bank(Transform plate)
        {
            var parts = new TideParts(plate, plate);
            vane = parts.Movement("LockFlag");
            WorkshopAnchor.Pin(parts.Node("LockFlag"));
            windows = new TideParts.Lamp(parts.Node("Signal_Bank").GetComponent<MeshRenderer>());
        }

        internal void Set(bool clear, bool snap)
        {
            target = clear ? 1f : 0f;
            if (snap) Move(target);
            if (clear) windows.Paint(new Color(.09f, 1.04f, .74f), new Color(.16f, .71f, .58f));
            else windows.Paint(new Color(1.12f, .45f, .052f), new Color(.82f, .41f, .08f));
        }

        internal void Step(float seconds, bool snap)
        {
            if (position == target) return;
            Move(snap ? target : Mathf.MoveTowards(position, target, seconds / .4f));
        }

        private void Move(float value)
        {
            position = value;
            vane.Spin(Mathf.SmoothStep(0f, 90f, value));
        }
    }
}

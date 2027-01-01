using System;
using UnityEngine;

[Flags]
public enum OperatorAction
{
    None = 0, Sprint = 1, Crouch = 2, Jump = 4, Fire = 8, Aim = 16, Reload = 32,
    Interact = 64, Pulse = 128, ChangeWeapon = 256, LeanLeft = 512, LeanRight = 1024, Inspect = 2048,
    Knife = 4096, Throw = 8192, CycleGear = 16384, ToggleView = 32768,
    Primary = 65536, Secondary = 131072, Magnetic = 262144, Deploy = 524288,
    SwapShoulder = 1048576, Guard = 2097152, ThrowHeld = 4194304, Maul = 8388608
}

public readonly struct OperatorInput
{
    public readonly Vector2 Move, LookDegrees;
    public readonly OperatorAction Actions;
    public OperatorInput(Vector2 move, Vector2 lookDegrees, OperatorAction actions)
    {
        Move = Vector2.ClampMagnitude(move,1f);
        LookDegrees = lookDegrees;
        Actions = actions;
    }
    public bool Has(OperatorAction action) => (Actions & action) != 0;
    public static OperatorInput Read(float sensitivity)
    {
        var prefs = GameSettings.Current;
        var move = new Vector2((prefs.Held(BindingAction.MoveRight)?1:0)-(prefs.Held(BindingAction.MoveLeft)?1:0),
            (prefs.Held(BindingAction.MoveForward)?1:0)-(prefs.Held(BindingAction.MoveBackward)?1:0));
        var look = new Vector2(Input.GetAxisRaw("Mouse X"),Input.GetAxisRaw("Mouse Y")*(prefs.invertY?-1f:1f))*sensitivity;
        OperatorAction actions = OperatorAction.None;
        if (prefs.Held(BindingAction.Sprint)) actions |= OperatorAction.Sprint;
        if (prefs.Held(BindingAction.Crouch)) actions |= OperatorAction.Crouch;
        if (prefs.Held(BindingAction.LeanLeft)) actions |= OperatorAction.LeanLeft;
        if (prefs.Held(BindingAction.LeanRight)) actions |= OperatorAction.LeanRight;
        if (prefs.Pressed(BindingAction.Jump)) actions |= OperatorAction.Jump;
        if (prefs.Held(BindingAction.Guard)) actions |= OperatorAction.Guard;
        if (prefs.Held(BindingAction.Fire)) actions |= OperatorAction.Fire;
        if (prefs.Held(BindingAction.Aim)) actions |= OperatorAction.Aim;
        if (prefs.Pressed(BindingAction.Interact)) actions |= OperatorAction.Interact;
        if (prefs.Pressed(BindingAction.Pulse)) actions |= OperatorAction.Pulse;
        if (prefs.Pressed(BindingAction.Reload)) actions |= OperatorAction.Reload;
        if (prefs.Pressed(BindingAction.Inspect)) actions |= OperatorAction.Inspect;
        if (prefs.Pressed(BindingAction.Knife)) actions |= OperatorAction.Knife;
        if (prefs.Pressed(BindingAction.Throw)) actions |= OperatorAction.Throw;
        if (prefs.Held(BindingAction.Throw)) actions |= OperatorAction.ThrowHeld;
        if (prefs.Pressed(BindingAction.CycleGear)) actions |= OperatorAction.CycleGear;
        if (prefs.Pressed(BindingAction.ToggleView)) actions |= OperatorAction.ToggleView;
        if (prefs.Pressed(BindingAction.SwapShoulder)) actions |= OperatorAction.SwapShoulder;
        if (prefs.Pressed(BindingAction.Primary)) actions |= OperatorAction.Primary;
        if (prefs.Pressed(BindingAction.Secondary)) actions |= OperatorAction.Secondary;
        if (prefs.Pressed(BindingAction.Magnetic)) actions |= OperatorAction.Magnetic;
        if (prefs.Pressed(BindingAction.Maul)) actions |= OperatorAction.Maul;
        if (prefs.Pressed(BindingAction.Deploy)) actions |= OperatorAction.Deploy;
        if (prefs.Pressed(BindingAction.ChangeWeapon) || Input.mouseScrollDelta.y != 0f) actions |= OperatorAction.ChangeWeapon;
        return new OperatorInput(move,look,actions);
    }
}

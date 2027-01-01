using System;
using UnityEngine;

// Stable serialized indices. Append new actions and migrate old binding arrays when the schema changes.
public enum BindingAction
{
    MoveForward = 0, MoveBackward = 1, MoveLeft = 2, MoveRight = 3, Fire = 4, Aim = 5,
    Interact = 6, Jump = 7, Crouch = 8, Sprint = 9, ChangeWeapon = 10, Reload = 11, Pulse = 12, Pause = 13,
    LeanLeft = 14, LeanRight = 15, Inspect = 16, Knife = 17, Throw = 18, CycleGear = 19, ToggleView = 20,
    Primary = 21, Secondary = 22, Magnetic = 23, Deploy = 24, SwapShoulder = 25, Guard = 26, Maul = 27
}

[Serializable]
public sealed class GameSettings
{
    public const int CurrentVersion = 8;
    private static readonly KeyCode[] DefaultKeys =
    {
        KeyCode.W, KeyCode.S, KeyCode.A, KeyCode.D, KeyCode.Mouse0, KeyCode.Mouse1,
        KeyCode.E, KeyCode.Space, KeyCode.LeftControl, KeyCode.LeftShift, KeyCode.Tab,
        KeyCode.R, KeyCode.Q, KeyCode.Escape, KeyCode.Z, KeyCode.C, KeyCode.I,
        KeyCode.F, KeyCode.G, KeyCode.X, KeyCode.V, KeyCode.Alpha1, KeyCode.Alpha2, KeyCode.Alpha3, KeyCode.Alpha4,
        KeyCode.B, KeyCode.T, KeyCode.Alpha5
    };
    private static GameSettings current;
    public static GameSettings Current
    {
        get => current ??= new GameSettings();
        set => current = value ?? throw new ArgumentNullException(nameof(value));
    }

    public int version = CurrentVersion;
    public float masterVolume = 1f, ambienceVolume = .85f, musicVolume = .7f, effectsVolume = 1f;
    public float sensitivity = 2.2f, fieldOfView = 78f, hudScale = 1f;
    public bool invertY, reducedMotion, subtitles = true, fullscreen;
    // Negative form keeps contextual help on for existing version 1 and 2 profiles.
    public bool hideHints;
    public Color damageColor = new Color(.95f, .15f, .08f, 1f);
    public int qualityLevel, width = 1600, height = 900, targetFps = 120;
    [SerializeField] private KeyCode[] bindings = (KeyCode[])DefaultKeys.Clone();

    // Obtain display defaults on the Unity main thread. Loading settings does not apply graphics or audio.
    public static GameSettings Defaults()
    {
        var result = new GameSettings { qualityLevel = QualitySettings.GetQualityLevel(), fullscreen = Screen.fullScreen };
        if (ValidResolution(Screen.width, Screen.height))
        {
            result.width = Screen.width;
            result.height = Screen.height;
        }
        return result;
    }

    public GameSettings Clone()
    {
        var copy = (GameSettings)MemberwiseClone();
        copy.bindings = (KeyCode[])bindings?.Clone();
        return copy;
    }

    public void ResetBindings() => bindings = (KeyCode[])DefaultKeys.Clone();

    public KeyCode Binding(BindingAction action)
    {
        if (!ValidAction(action)) throw new ArgumentOutOfRangeException(nameof(action));
        int index = (int)action;
        return bindings == null || bindings.Length != DefaultKeys.Length || bindings[index] == KeyCode.None
            ? DefaultKeys[index] : bindings[index];
    }

    // Escape is always a secondary binding for Pause. It can never migrate to a gameplay command.
    public bool Held(BindingAction action) => Input.GetKey(Binding(action)) ||
        (action == BindingAction.Pause && Input.GetKey(KeyCode.Escape));

    public bool Pressed(BindingAction action) => Input.GetKeyDown(Binding(action)) ||
        (action == BindingAction.Pause && Input.GetKeyDown(KeyCode.Escape));

    public bool TryGetConflict(BindingAction action, KeyCode key, out BindingAction conflict)
    {
        conflict = default;
        if (key == KeyCode.Escape && action != BindingAction.Pause)
        {
            conflict = BindingAction.Pause;
            return true;
        }
        for (int i = 0; i < DefaultKeys.Length; ++i)
        {
            var other = (BindingAction)i;
            if (action == other || Binding(other) != key) continue;
            conflict = other;
            return true;
        }
        return false;
    }

    public bool TryBind(BindingAction action, KeyCode key, out string error, bool swap = false)
    {
        error = "";
        if (!ValidAction(action)) { error = "invalid_action"; return false; }
        if (!ValidKey(key)) { error = "invalid_key"; return false; }
        if (key == KeyCode.Escape && action != BindingAction.Pause) { error = "escape_reserved"; return false; }
        if (bindings == null || bindings.Length != DefaultKeys.Length) { error = "invalid_bindings"; return false; }
        if (TryGetConflict(action, key, out var conflict))
        {
            if (!swap) { error = "binding_conflict"; return false; }
            KeyCode old = bindings[(int)action];
            if (old == KeyCode.Escape) { error = "escape_reserved"; return false; }
            bindings[(int)conflict] = old;
        }
        bindings[(int)action] = key;
        return true;
    }

    // Called on a verified deserialized copy only. Old custom layouts keep every key.
    internal bool UpgradeFromDisk()
    {
        if(version==CurrentVersion)return true;
        // Version one ends at Pause. Version two also stores both lean keys.
        int validLength=version==1 ? (int)BindingAction.LeanLeft :
            version==2 ? (int)BindingAction.Inspect :
            version==3 ? (int)BindingAction.Knife :
            version==4 ? (int)BindingAction.Deploy :
            version==5 ? (int)BindingAction.SwapShoulder :
            version==6 ? (int)BindingAction.Guard :
            version==7 ? (int)BindingAction.Maul : -1;
        if(bindings==null || bindings.Length!=validLength) return false;
        int first=bindings.Length;
        Array.Resize(ref bindings,DefaultKeys.Length);
        for(int i=first;i<bindings.Length;i++)
        {
            var key=DefaultKeys[i];
            if(Array.IndexOf(bindings,key,0,i)>=0)
            {
                // Preserve every assigned key, including I and H if both were in use.
                var choices=i==(int)BindingAction.Maul
                    ? new[]{KeyCode.Alpha6,KeyCode.Alpha7,KeyCode.Y,KeyCode.H,KeyCode.Mouse3,KeyCode.Mouse4}
                    : i==(int)BindingAction.Guard
                    ? new[]{KeyCode.H,KeyCode.Y,KeyCode.K,KeyCode.N,KeyCode.Mouse3,KeyCode.Mouse4}
                    : i==(int)BindingAction.SwapShoulder
                    ? new[]{KeyCode.N,KeyCode.H,KeyCode.T,KeyCode.K,KeyCode.Mouse3,KeyCode.Mouse4}
                    : i==(int)BindingAction.Inspect
                    ? new[]{KeyCode.H,KeyCode.T,KeyCode.K,KeyCode.B,KeyCode.F,KeyCode.Mouse3,KeyCode.Mouse4}
                    : new[]{KeyCode.X,KeyCode.V,KeyCode.G,KeyCode.B,KeyCode.F,KeyCode.Mouse3,KeyCode.Mouse4};
                foreach(var candidate in choices)
                {
                    if(Array.IndexOf(bindings,candidate,0,i)>=0)continue;
                    key=candidate;
                    break;
                }
                if(Array.IndexOf(bindings,key,0,i)>=0)
                    for(int k=(int)KeyCode.A;k<=(int)KeyCode.Z;k++)
                    {
                        if(Array.IndexOf(bindings,(KeyCode)k,0,i)>=0)continue;
                        key=(KeyCode)k;
                        break;
                    }
            }
            if(Array.IndexOf(bindings,key,0,i)>=0)
                for(int k=(int)KeyCode.Alpha0;k<=(int)KeyCode.Alpha9;k++)
                {
                    if(Array.IndexOf(bindings,(KeyCode)k,0,i)>=0)continue;
                    key=(KeyCode)k;
                    break;
                }
            bindings[i]=key;
        }
        version=CurrentVersion;
        return true;
    }

    public bool Validate(out string error)
    {
        error = "";
        if (version != CurrentVersion) error = "unsupported_version";
        else if (!Unit(masterVolume) || !Unit(ambienceVolume) || !Unit(musicVolume) || !Unit(effectsVolume)) error = "invalid_volume";
        else if (!(sensitivity >= .6f && sensitivity <= 4f)) error = "invalid_sensitivity";
        else if (!(fieldOfView >= 65f && fieldOfView <= 100f)) error = "invalid_fov";
        else if (!(hudScale >= .75f && hudScale <= 1.5f)) error = "invalid_hud_scale";
        else if (!Unit(damageColor.r) || !Unit(damageColor.g) || !Unit(damageColor.b) || !Unit(damageColor.a)) error = "invalid_damage_color";
        else if (qualityLevel < 0 || qualityLevel >= QualitySettings.names.Length) error = "invalid_quality";
        else if (!ValidResolution(width, height)) error = "invalid_resolution";
        else if (targetFps != -1 && (targetFps < 30 || targetFps > 360)) error = "invalid_frame_rate";
        else if (bindings == null || bindings.Length != DefaultKeys.Length) error = "invalid_bindings";
        else
        {
            for (int i = 0; i < bindings.Length; ++i)
                if (!ValidKey(bindings[i]) || TryGetConflict((BindingAction)i, bindings[i], out _))
                { error = "invalid_bindings"; break; }
        }
        return error.Length == 0;
    }

    private static bool ValidAction(BindingAction action) => (uint)action < (uint)DefaultKeys.Length;
    private static bool ValidKey(KeyCode key) => key != KeyCode.None && Enum.IsDefined(typeof(KeyCode), key);
    private static bool Unit(float value) => value >= 0 && value <= 1;
    private static bool ValidResolution(int w, int h) => w >= 640 && w <= 16384 && h >= 360 && h <= 16384;
}

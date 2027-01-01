using System;
using UnityEngine;
using UnityEngine.UIElements;

// Separate runtime panels share one dynamic font atlas, but never share panel ownership or sorting.
public static class HeliosUI
{
    private static Font chinese;
    private static bool ownsFont;
    private static readonly string[] PreferredFonts = { "Microsoft YaHei", "Microsoft YaHei UI", "SimHei", "SimSun" };

    internal static bool CoversMenu(Font face) => face && face.HasCharacter('铁') && face.HasCharacter('潮')
        && face.HasCharacter('禁') && face.HasCharacter('区') && face.HasCharacter('铸')
        && face.HasCharacter('云') && face.HasCharacter('阵') && face.HasCharacter('芯') && face.HasCharacter('鳐');

    private static Font InterfaceFont()
    {
        // A missing OS family may silently resolve to a Latin-only fallback.
        bool tryLocal=true;
#if UNITY_EDITOR || TIDE_QA
        tryLocal=Array.IndexOf(Environment.GetCommandLineArgs(),"-packagedfont")<0;
#endif
        if (tryLocal)
        {
            var local = Font.CreateDynamicFontFromOSFont(PreferredFonts, 48);
            if (CoversMenu(local))
            {
                ownsFont=true;
                local.hideFlags=HideFlags.HideAndDontSave;
                return local;
            }
            if (local) UnityEngine.Object.Destroy(local);
        }

        // Imported fonts belong to Resources. Never destroy or flag these as transient.
        ownsFont=false;
        var packaged = Resources.Load<Font>("NotoSansCJKsc-Regular");
        if (!CoversMenu(packaged)) throw new InvalidOperationException("Missing Chinese interface font.");
#if UNITY_EDITOR || TIDE_QA
        Debug.Log("UI_FONT packaged=True glyphs=True");
#endif
        return packaged;
    }

    public static PanelSettings CreatePanel(float sortingOrder)
    {
        // A serialized template brings the editor's ICU data into the player. Each
        // document still owns a separate clone so HUD and modal sorting stay isolated.
        var template = Resources.Load<PanelSettings>("HeliosPanel");
        var panel = template ? UnityEngine.Object.Instantiate(template) : ScriptableObject.CreateInstance<PanelSettings>();
        panel.name = "Helios " + sortingOrder;
        panel.hideFlags = HideFlags.DontSave;
        panel.scaleMode = PanelScaleMode.ScaleWithScreenSize;
        panel.referenceResolution = new Vector2Int(1600, 900);
        panel.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
        panel.match = 1f;
        panel.sortingOrder = sortingOrder;
        panel.clearColor = false;
        panel.themeStyleSheet = Resources.Load<ThemeStyleSheet>("HeliosTheme");
        return panel;
    }

    public static void ApplyFont(VisualElement root)
    {
        if (root == null) throw new ArgumentNullException(nameof(root));
        if (!chinese)
        {
            chinese = InterfaceFont();
            Application.quitting -= ReleaseFonts;
            Application.quitting += ReleaseFonts;
        }
        root.style.unityFont = chinese;
        root.style.unityFontDefinition = FontDefinition.FromFont(chinese);
    }

    public static string KeyName(BindingAction action) => KeyName(GameSettings.Current.Binding(action));

    // Limited-space glyphs, with full names retained in the key editor and
    // pause help. Mouse3/4 are numbered after primary, secondary and wheel.
    public static string Glyph(KeyCode key) => key switch
    {
        KeyCode.Mouse0=>"M1", KeyCode.Mouse1=>"M2", KeyCode.Mouse2=>"M3",
        KeyCode.Mouse3=>"M4", KeyCode.Mouse4=>"M5", KeyCode.Mouse5=>"M6", KeyCode.Mouse6=>"M7",
        KeyCode.LeftShift=>"LSh", KeyCode.RightShift=>"RSh",
        KeyCode.LeftControl=>"左控", KeyCode.RightControl=>"右控",
        KeyCode.LeftAlt=>"左Alt", KeyCode.RightAlt=>"右Alt",
        KeyCode.UpArrow=>"↑", KeyCode.DownArrow=>"↓",
        KeyCode.LeftArrow=>"←", KeyCode.RightArrow=>"→",
        KeyCode.Return=>"回车",KeyCode.CapsLock=>"大写",KeyCode.Backspace=>"退格",
        KeyCode.Delete=>"Del", KeyCode.Insert=>"Ins",
        KeyCode.PageDown=>"Pg↓",KeyCode.PageUp=>"Pg↑",
        KeyCode.LeftBracket=>"[",KeyCode.RightBracket=>"]",
        KeyCode.KeypadPeriod=>"N.",KeyCode.KeypadDivide=>"N/",KeyCode.KeypadMultiply=>"N*",
        KeyCode.KeypadMinus=>"N-",KeyCode.KeypadPlus=>"N+",KeyCode.KeypadEquals=>"N=",
        KeyCode.KeypadEnter=>"N回车",
        KeyCode.Semicolon=>";",KeyCode.Equals=>"=",KeyCode.Minus=>"-",
        KeyCode.Backslash=>"\\",KeyCode.Slash=>"/",KeyCode.Comma=>",",KeyCode.Period=>".",
        KeyCode.Quote=>"'",KeyCode.BackQuote=>"`",
        _ when key>=KeyCode.Keypad0 && key<=KeyCode.Keypad9=>"N"+((int)key-(int)KeyCode.Keypad0),
        _=>KeyName(key)
    };

    public static string KeyName(KeyCode key) => key switch
    {
        KeyCode.Mouse0 => "鼠标左键", KeyCode.Mouse1 => "鼠标右键", KeyCode.Mouse2 => "鼠标中键",
        KeyCode.Mouse3 => "鼠标侧键 1", KeyCode.Mouse4 => "鼠标侧键 2",
        KeyCode.LeftShift => "左 Shift", KeyCode.RightShift => "右 Shift",
        KeyCode.LeftControl => "左 Ctrl", KeyCode.RightControl => "右 Ctrl",
        KeyCode.LeftAlt => "左 Alt", KeyCode.RightAlt => "右 Alt",
        KeyCode.Space => "空格", KeyCode.Escape => "Esc", KeyCode.Return => "Enter",
        KeyCode.UpArrow => "上方向键", KeyCode.DownArrow => "下方向键",
        KeyCode.LeftArrow => "左方向键", KeyCode.RightArrow => "右方向键",
        _ => key >= KeyCode.Alpha0 && key <= KeyCode.Alpha9 ? ((int)key - (int)KeyCode.Alpha0).ToString() : key.ToString()
    };

    private static void ReleaseFonts()
    {
        Application.quitting -= ReleaseFonts;
        if (ownsFont && chinese) UnityEngine.Object.Destroy(chinese);
        ownsFont = false;
        chinese = null;
    }
}

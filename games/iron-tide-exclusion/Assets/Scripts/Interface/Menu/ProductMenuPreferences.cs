using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using static HeliosUI;

public sealed partial class ProductMenuController
{
    private static readonly string[] Tabs = { "画面", "音频", "视角", "移动键位", "射击键位", "装置键位", "辅助" };
    private static readonly string[] Actions =
    { "前进", "后退", "向左移动", "向右移动", "开火", "瞄准", "交互", "跳跃", "下蹲", "冲刺", "切换武器", "换弹", "战术脉冲", "暂停菜单", "左探身（按住）", "右探身（按住）", "检视武器", "快刀", "投掷装置", "切换装置", "切换第一 / 第三人称", "棱镜步枪", "熔炉霰弹枪", "电磁炮", "布置链弧投射器", "第三人称换肩", "回涌盾（按住）", "D8 振击锤" };
    private static readonly BindingAction[] Movement =
    { BindingAction.MoveForward, BindingAction.MoveBackward, BindingAction.MoveLeft, BindingAction.MoveRight,
      BindingAction.Jump, BindingAction.Crouch, BindingAction.Sprint, BindingAction.LeanLeft, BindingAction.LeanRight,
      BindingAction.ToggleView, BindingAction.SwapShoulder };
    private static readonly BindingAction[] Combat =
    { BindingAction.Fire, BindingAction.Aim, BindingAction.Reload, BindingAction.ChangeWeapon, BindingAction.Pulse,
      BindingAction.Inspect, BindingAction.Primary, BindingAction.Secondary, BindingAction.Magnetic, BindingAction.Maul };
    private static readonly BindingAction[] Tools =
    { BindingAction.Interact, BindingAction.Knife, BindingAction.Throw, BindingAction.CycleGear, BindingAction.Deploy, BindingAction.Guard, BindingAction.Pause };
    private static readonly KeyCode[] InputKeys = (KeyCode[])Enum.GetValues(typeof(KeyCode));
    private static readonly Color[] HitColors =
    {
        new Color(.95f, .15f, .08f), new Color(1f, .63f, .08f), new Color(.25f, .9f, 1f), new Color(1f, .4f, .76f)
    };
    private static readonly string[] ColorNames = { "朱红", "琥珀", "电青", "玫红" };

    private int tab, captureFrame, previewSeconds;
    private bool edited;
    private BindingAction? captureAction;
    private KeyCode pendingRelease;
    private GameSettings draft, previous;
    private double previewEnd;
    private Label previewText;

    private void Preferences()
    {
        section = Section.Preferences;
        draft = GameSettings.Current.Clone();
        edited = false;
        tab = 0;
        ShowTab();
    }

    private void SwitchTab(int direction)
    {
        view.Sounds.Tick();
        tab = (tab + direction + Tabs.Length) % Tabs.Length;
        ShowTab();
    }

    private void ShowTab(string selection = null)
    {
        changedFrame = Time.frameCount;
        view.Build("设置", "操作员偏好", true);
        var style = Resources.Load<StyleSheet>("Preferences");
        if (!style) throw new InvalidOperationException("Missing preferences style sheet.");
        view.Lane.styleSheets.Add(style);
        view.Lane.AddToClassList("preferences");
        var bar = MenuView.Box(view.Body, "tabs");
        for (int i = 0; i < Tabs.Length; ++i)
        {
            int index = i;
            var button = MenuView.Button(bar, "tab-" + index, "tab", () => SwitchTab(index - tab));
            button.EnableInClassList("active", i == tab);
            MenuView.Text(button, Tabs[i], "tab-label");
        }

        var panel = new PreferencePanel(view, draft, tab);
        switch (tab)
        {
            case 0: DisplayOptions(); break;
            case 1:
                Volume("master", "主音量", draft.masterVolume, value => draft.masterVolume = value);
                Volume("effects", "音效音量", draft.effectsVolume, value => draft.effectsVolume = value);
                Volume("ambience", "环境音量", draft.ambienceVolume, value => draft.ambienceVolume = value);
                Volume("music", "音乐音量", draft.musicVolume, value => draft.musicVolume = value);
                break;
            case 2:
                Slider("sensitivity", "鼠标灵敏度", draft.sensitivity, .6f, 4f, .1f, v => v.ToString("0.0"), v => draft.sensitivity = v);
                Toggle("invert", "反转垂直视角", data => data.invertY, value => draft.invertY = value);
                Slider("fov", "视野角度", draft.fieldOfView, 65, 100, 1, v => $"{v:0}°", v => draft.fieldOfView = v);
                break;
            case 3:
            case 4:
            case 5:
                foreach (var action in tab == 3 ? Movement : tab==4?Combat:Tools) KeyRow(action);
                break;
            case 6:
                Slider("scale", "界面缩放", draft.hudScale, .75f, 1.5f, .05f, Percent, v => draft.hudScale = v);
                Toggle("motion", "减轻镜头晃动", data => data.reducedMotion, value => draft.reducedMotion = value);
                Toggle("subtitles", "战斗声音提示", data => data.subtitles, value => draft.subtitles = value);
                Toggle("guidance", "操作提示", data => !data.hideHints, value => draft.hideHints = !value);
                var chip = new VisualElement { pickingMode = PickingMode.Ignore };
                chip.AddToClassList("swatch");
                chip.style.backgroundColor = draft.damageColor;
                Cycle("damage", "受击提示颜色", HitColors, data => data.damageColor,
                    color => { int idx = Array.IndexOf(HitColors, color); return idx < 0 ? "自定义" : ColorNames[idx]; },
                    color => { draft.damageColor = color; chip.style.backgroundColor = color; }, chip);
                break;
        }

        var controls = MenuView.Box(view.Body, "actions");
        panel.AddStatus(controls);
        void ActionButton(string id, string text, Action act)
        {
            void Press() { view.Sounds.Press(); act(); }
            var button = MenuView.Button(controls, id, "action", Press);
            MenuView.Text(button, text, "action-label");
            view.Register(button, Press);
        }
        ActionButton("reset", tab >= 3 && tab <= 5 ? "重置按键" : "恢复默认", ResetDraft);
        ActionButton("back", "返回", ExitPreferences);
        ActionButton("apply", "应用更改", ApplyPreferences);
        if (selection != null) view.SelectKey(selection);
        panel.AddGuide(view.Lane);
    }

    private static string Percent(float value) => $"{Mathf.RoundToInt(value * 100)}%";

    private void DisplayOptions()
    {
        var sizes = new List<Vector2Int>();
        var window = new Vector2Int(draft.width, draft.height);
        void Add(int width, int height)
        {
            var size = new Vector2Int(width, height);
            if (width >= 640 && height >= 360 && !sizes.Contains(size)) sizes.Add(size);
        }
        foreach (var resolution in Screen.resolutions) Add(resolution.width, resolution.height);
        Add(window.x, window.y);
        Add(1280, 720);
        Add(1600, 900);
        Add(1920, 1080);
        sizes.Sort((a, b) => a.x != b.x ? a.x.CompareTo(b.x) : a.y.CompareTo(b.y));
        Cycle("resolution", "分辨率", sizes.ToArray(), data => new Vector2Int(data.width, data.height), s => $"{s.x} × {s.y}",
            s => { draft.width = s.x; draft.height = s.y; });
        Toggle("fullscreen", "全屏显示", data => data.fullscreen, value => draft.fullscreen = value);
        var indices = new int[QualitySettings.names.Length];
        for (int i = 0; i < indices.Length; ++i) indices[i] = i;
        string[] labels = { "极低", "低", "中", "高", "很高", "超高" };
        Cycle("quality", "画面质量", indices, data => data.qualityLevel,
            i => i < labels.Length ? labels[i] : QualitySettings.names[i], i => draft.qualityLevel = i);
        Cycle("framerate", "帧率上限", new[] { 30, 60, 90, 120, 144, 165, 240, -1 }, data => data.targetFps,
            fps => fps < 0 ? "不限" : $"{fps} FPS", fps => draft.targetFps = fps);
    }

    private VisualElement Option(string id, string title)
    {
        // Match setup also uses Option but has no settings panel.
        var parent = section == Section.Preferences ? view.Body.Q("preference-rows") : view.Body;
        var row = MenuView.Box(parent, "option");
        row.name = id;
        MenuView.Text(row, title, "option-name");
        return row;
    }

    private void Toggle(string key, string label, Func<GameSettings, bool> read, Action<bool> set) =>
        Cycle(key, label, new[] { false, true }, read, value => value ? "开启" : "关闭", set);

    private void Cycle<T>(string key, string caption, T[] values, Func<GameSettings, T> read, Func<T, string> format,
        Action<T> set, VisualElement sample = null)
    {
        var row = Option(key, caption);
        var panel = row.GetFirstAncestorOfType<PreferencePanel>();
        T current = read(draft);
        var saved = read(GameSettings.Current);
        row.userData = format(saved);
        row.EnableInClassList("modified", !EqualityComparer<T>.Default.Equals(saved, current));
        if (sample != null) row.Add(sample);
        int index = Array.IndexOf(values, current);
        Label label = null;
        void Step(int delta)
        {
            if (values.Length == 0) return;
            index = index < 0 ? (delta < 0 ? values.Length - 1 : 0) : (index + delta + values.Length) % values.Length;
            set(values[index]);
            label.text = format(values[index]);
            row.EnableInClassList("modified", !EqualityComparer<T>.Default.Equals(saved, values[index]));
            edited = true;
            panel.Adjusted(row);
        }
        MenuView.Button(row, key + "-prev", "level", () => Step(-1)).Add(new MenuChevron(true));
        var center = MenuView.Button(row, key + "-value", "cycle-center", () => Step(1));
        label = MenuView.Text(center, format(current), "option-value");
        MenuView.Button(row, key + "-next", "level", () => Step(1)).Add(new MenuChevron());
        row.RegisterCallback<ClickEvent>(evt => { if (evt.target == row && evt.button == 0) Step(1); });
        view.Register(row, () => Step(1), "使用左右方向键或单击选项调整。", Step);
    }

    private void Volume(string key, string title, float initial, Action<float> set) =>
        Slider(key, title, initial, 0, 1, .01f, Percent, set);

    private void Slider(string id, string title, float initial, float lower, float upper, float step,
        Func<float, string> format, Action<float> set)
    {
        var row = Option(id, title);
        var panel = row.GetFirstAncestorOfType<PreferencePanel>();
        float value = initial;
        float saved = PreferencePanel.SliderValue(id, GameSettings.Current);
        row.userData = format(saved);
        var decrease = MenuView.Button(row, id + "-prev", "level", null);
        decrease.Add(new MenuChevron(true));
        var rail = MenuView.Box(row, "rail");
        var track = MenuView.Box(rail, "rail-track");
        track.pickingMode = PickingMode.Ignore;
        var fill = MenuView.Box(track, "rail-fill");
        fill.pickingMode = PickingMode.Ignore;
        MenuView.Box(fill, "rail-handle").pickingMode = PickingMode.Ignore;
        var increase = MenuView.Button(row, id + "-next", "level", null);
        increase.Add(new MenuChevron());
        var label = MenuView.Text(row, format(initial), "option-value");
        label.AddToClassList("numeric");
        decrease.clicked += () => Set(value - step);
        increase.clicked += () => Set(value + step);
        void Refresh()
        {
            label.text = format(value);
            fill.style.width = Length.Percent(100f * Mathf.InverseLerp(lower, upper, value));
            row.EnableInClassList("modified", value != saved);
        }
        void Set(float requested)
        {
            float rounded = Mathf.Clamp(lower + Mathf.Round((requested - lower) / step) * step, lower, upper);
            if (Mathf.Approximately(rounded, value)) return;
            // Returning to the stored tick must not create a phantom change from float drift.
            value = Mathf.Approximately(saved, rounded) ? saved : rounded;
            set(value);
            edited = true;
            Refresh();
            panel.Adjusted(row);
        }
        void Drag(float x) => Set(Mathf.Lerp(lower, upper, x / Mathf.Max(1, rail.layout.width)));
        rail.RegisterCallback<PointerDownEvent>(evt =>
        {
            if (evt.button != 0) return;
            view.SelectKey(id);
            rail.CapturePointer(evt.pointerId);
            Drag(evt.localPosition.x);
            evt.StopPropagation();
        });
        rail.RegisterCallback<PointerMoveEvent>(evt => { if (rail.HasPointerCapture(evt.pointerId)) Drag(evt.localPosition.x); });
        rail.RegisterCallback<PointerUpEvent>(evt => { if (rail.HasPointerCapture(evt.pointerId)) rail.ReleasePointer(evt.pointerId); });
        Refresh();
        view.Register(row, () => view.Move(1), "拖动滑块或使用左右方向键调整。", amount => Set(value + amount * step));
    }


    private void KeyRow(BindingAction action)
    {
        string id = "key-" + action;
        var row = Option(id, Actions[(int)action]);
        row.userData = action;
        row.EnableInClassList("modified", GameSettings.Current.Binding(action) != draft.Binding(action));
        var cap = MenuView.Button(row, id + "-bind", "keycap", () => BeginCapture(action));
        var text = KeyName(draft.Binding(action));
        MenuView.Text(cap, text, "option-value").EnableInClassList("long-key", text.Length > 12);
        row.RegisterCallback<ClickEvent>(evt => { if (evt.target == row && evt.button == 0) BeginCapture(action); });
        view.Register(row, () => BeginCapture(action), "单击按键或按 Enter 重新绑定。按键冲突时可交换。");
    }

    private void BeginCapture(BindingAction action)
    {
        view.SelectKey("key-" + action);
        view.Sounds.Press();
        captureAction = action;
        pendingRelease = KeyCode.None;
        captureFrame = changedFrame = Time.frameCount;
        void Cancel() { captureAction = null; pendingRelease = KeyCode.None; Dismiss(); }
        cancelModal = Cancel;
        view.Prompt("绑定「" + Actions[(int)action] + "」",
            $"当前按键为 {KeyName(draft.Binding(action))}。\n按下新的键盘键或鼠标按键，按 Esc 取消。", "", null, Cancel, warning: false);
    }

    private void AcceptKey(KeyCode key)
    {
        if (captureAction == null) return;
        var action = captureAction.Value;
        captureAction = null;
        Dismiss();
        var original = draft.Binding(action);
        if (original == key) return;
        void Assign(bool swap)
        {
            if (!draft.TryBind(action, key, out string reason, swap))
            {
                view.Note(reason == "escape_reserved" ? "Esc 为暂停菜单保留，请选择其他按键。" : "此按键无法使用，请选择其他按键。", true);
                return;
            }
            edited = true;
            ShowTab("key-" + action);
        }
        if (!draft.TryGetConflict(action, key, out var other)) { Assign(false); return; }
        if (original == KeyCode.Escape || key == KeyCode.Escape)
        {
            view.Note("Esc 始终保留给暂停菜单，请先选择一个空闲的按键。", true);
            return;
        }
        string message = $"{KeyName(key)} 已绑定「{Actions[(int)other]}」。\n交换后，「{Actions[(int)action]}」使用 {KeyName(key)}，「{Actions[(int)other]}」使用 {KeyName(original)}。";
        Confirm("交换按键？", message, "交换", () => Assign(true));
    }

    private void ResetDraft()
    {
        bool keysOnly = tab >= 3 && tab <= 5;
        Confirm(keysOnly ? "重置全部按键？" : "恢复默认设置？",
            keysOnly ? "移动、射击和装置键位都会恢复默认。选择「应用更改」后生效。" :
                "所有分组和按键将恢复默认。选择「应用更改」后生效。",
            "恢复默认", () =>
            {
                if (keysOnly) draft.ResetBindings();
                else draft = GameSettings.Defaults();
                edited = true;
                ShowTab("reset");
            });
    }

    private void ExitPreferences()
    {
        if (!HasPendingChanges()) { Commands("settings"); return; }
        Confirm("放弃未应用的更改？", "退出设置后，本次尚未应用的调整会丢失。", "放弃更改", () => Commands("settings"));
    }

    // Compare all serialized fields, including bindings, only on Apply or Back.
    private bool HasPendingChanges() => edited && JsonUtility.ToJson(draft) != JsonUtility.ToJson(GameSettings.Current);

    // F1 is a gameplay shortcut. Do not apply any uncommitted menu changes.
    public void SetHintsEnabled(bool enabled)
    {
        if (GameSettings.Current.hideHints == !enabled) return;
        var notice = ChangeHints(GameSettings.Current, enabled, menuProbe || bypass ? null : preferences);
        HUDController.Instance?.ShowMessage(notice.text, notice.seconds);
    }

    internal static (string text, float seconds) ChangeHints(GameSettings active, bool enabled, SettingsStore store)
    {
        active.hideHints = !enabled;
        string state = enabled ? "操作提示已开启" : "操作提示已关闭";
        if (store != null && store.TrySave(active, out _)) return (state, 1.6f);
        return (state + "，未能保存，仅本次生效", 2.8f);
    }

    private bool ApplyToGame(GameSettings settings)
    {
        GameSettings.Current = settings;
        if (menuProbe || bypass) return true;
        try
        {
            int quality=QualitySettings.GetQualityLevel();
            if (applySettings != null) applySettings(settings);
            else
            {
                PlayerController.BaseFov = settings.fieldOfView;
                PlayerController.MouseSensitivity = settings.sensitivity;
                AudioListener.volume = settings.masterVolume;
                if (QualitySettings.GetQualityLevel() != settings.qualityLevel) QualitySettings.SetQualityLevel(settings.qualityLevel);
                Application.targetFrameRate = settings.targetFps;
                if (Screen.width != settings.width || Screen.height != settings.height || Screen.fullScreen != settings.fullscreen)
                    Screen.SetResolution(settings.width, settings.height, settings.fullscreen);
            }
            if(quality!=QualitySettings.GetQualityLevel()) bench?.QualityChanged();
            return true;
        }
        catch (Exception ex)
        {
            Debug.LogException(ex, this);
            return false;
        }
    }

    private void ApplyPreferences()
    {
        if (!HasPendingChanges()) { Commands("settings"); return; }
        if (!draft.Validate(out _)) { view.Note("设置超出可用范围，请重新调整或恢复默认。", true); return; }
        previous = GameSettings.Current.Clone();
        if (!ApplyToGame(draft.Clone()))
        {
            CancelPreview();
            view.Note("无法应用更改，请重新选择。", true);
            return;
        }
        if (draft.width == previous.width && draft.height == previous.height && draft.fullscreen == previous.fullscreen)
        {
            CommitPreferences();
            return;
        }

        previewEnd = Time.realtimeSinceStartupAsDouble + 15d;
        previewSeconds = 15;
        changedFrame = Time.frameCount;
        cancelModal = RevertDisplay;
        previewText = view.Prompt("保留显示设置？", Countdown(15), "保留更改", CommitPreferences, RevertDisplay, "还原", false);
    }

    private static string Countdown(int seconds) => $"请确认画面显示正常。{seconds} 秒后将自动还原原有设置。";

    private void CommitPreferences()
    {
        if (previous == null) return;
        if (view.InDialog) Dismiss();
        previewText = null;
        if (!menuProbe && !bypass && !preferences.TrySave(GameSettings.Current, out var error))
        {
            CancelPreview();
            view.Note(error == "unsupported_version"
                ? "已保留较新版本的设置文件，本次更改未保存。"
                : "保存失败，已撤销本次应用。请检查磁盘空间和写入权限。", true);
            return;
        }
        previous = null;
        edited = false;
        Commands("settings");
        view.Note("设置已应用。");
    }

    private void CancelPreview()
    {
        captureAction = null;
        pendingRelease = KeyCode.None;
        previewText = null;
        if (previous == null) return;
        var rollback = previous;
        previous = null;
        ApplyToGame(rollback);
    }

    private void RevertDisplay()
    {
        Dismiss();
        CancelPreview();
        draft.width = GameSettings.Current.width;
        draft.height = GameSettings.Current.height;
        draft.fullscreen = GameSettings.Current.fullscreen;
        ShowTab("resolution");
        view.Note("已还原显示设置，其他更改仍可继续编辑。");
    }

    internal static bool BindOnRelease(KeyCode key)=>
        key>=KeyCode.Mouse0 || key==KeyCode.LeftAlt || key==KeyCode.RightAlt;

    private bool UpdatePreferences()
    {
        if (section != Section.Preferences) return false;
        if (previewText != null)
        {
            int seconds = (int)Math.Ceiling(previewEnd - Time.realtimeSinceStartupAsDouble);
            if (seconds <= 0) { RevertDisplay(); return true; }
            if (previewSeconds != seconds) previewText.text = Countdown(previewSeconds = seconds);
        }
        if (captureAction == null) return false;
        if (Time.frameCount <= captureFrame) return true;
        if (Input.GetKeyDown(KeyCode.Escape)) { cancelModal(); return true; }
        if (pendingRelease != KeyCode.None)
        {
            // A mouse release must not click through. Alt must be released
            // on its own so switching applications cannot replace a binding.
            if (Input.GetKey(pendingRelease)) return true;
            var key = pendingRelease;
            pendingRelease = KeyCode.None;
            AcceptKey(key);
            return true;
        }
        if (!Input.anyKeyDown) return true;
        if (Input.GetMouseButtonDown(0))
        {
            Vector2 pointer = Input.mousePosition;
            pointer.y = Screen.height - pointer.y;
            var cancel = view.Root.Q<VisualElement>("cancel");
            if (cancel != null && cancel.worldBound.Contains(RuntimePanelUtils.ScreenToPanel(view.Root.panel, pointer))) return true;
        }
        foreach (var key in InputKeys)
        {
            if (key == KeyCode.None || key >= KeyCode.JoystickButton0 || !Input.GetKeyDown(key)) continue;
            if (BindOnRelease(key)) pendingRelease = key;
            else AcceptKey(key);
            break;
        }
        return true;
    }
}

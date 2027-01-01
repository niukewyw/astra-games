using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

// Owned by a single settings tab. The menu remains the only owner of focus and input.
internal sealed class PreferencePanel : VisualElement
{
    private static readonly BindingAction[] Bindings = (BindingAction[])Enum.GetValues(typeof(BindingAction));
    private static readonly string[] Sliders = { "master", "effects", "ambience", "music", "sensitivity", "fov", "scale" };
    private readonly MenuView view;
    private readonly GameSettings draft;
    private readonly bool bindingTab;
    private readonly Label title, readout, detail, original;
    private readonly Diagram diagram;
    private readonly Dictionary<KeyCode, Label> keys = new Dictionary<KeyCode, Label>();
    private readonly VisualElement keyboard;
    private Label highlighted, status, enter, horizontal;
    private VisualElement selected;
    private int changes;

    public PreferencePanel(MenuView view, GameSettings draft, int tab)
    {
        this.view = view;
        this.draft = draft;
        bindingTab = tab >= 3 && tab <= 5;
        view.Body.Add(this);
        AddToClassList("pref-panel");
        var rows = MenuView.Box(this, "pref-rows");
        rows.name = "preference-rows";
        if (bindingTab) rows.AddToClassList(tab == 3 ? "movement" : tab == 4 ? "combat" : "tools");

        var info = MenuView.Box(this, "pref-info");
        title = MenuView.Text(info, "", "pref-title");
        var drawing = MenuView.Box(info, "pref-drawing");
        diagram = new Diagram(draft);
        drawing.Add(diagram);
        if (bindingTab) keyboard = Keyboard(drawing);
        readout = MenuView.Text(info, "", "pref-readout");
        detail = MenuView.Text(info, "", "pref-description");
        original = MenuView.Text(info, "", "pref-original");
        view.SelectionChanged += FocusRow;
    }

    public void AddStatus(VisualElement controls)
    {
        status = MenuView.Text(controls, "", "pref-status");
        UpdateStatus();
    }

    public void AddGuide(VisualElement lane)
    {
        var guide = MenuView.Box(lane, "pref-guide");
        void Cap(string text) => MenuView.Text(guide, text, "pref-cap").EnableInClassList("arrow", text.Length == 1);
        Label Legend(string text) => MenuView.Text(guide, text, "pref-legend");
        Cap("↑"); Cap("↓"); Legend("选择");
        Cap("←"); Cap("→"); horizontal = Legend("");
        Cap("Tab"); Legend("下一组");
        Cap("Shift"); MenuView.Text(guide, "+", "pref-combo"); Cap("Tab"); Legend("上一组");
        Cap("Enter"); enter = Legend("");
        Cap("Esc"); Legend("返回");
        Guide();
    }

    private void Guide()
    {
        if (enter == null || selected == null) return;
        bool binding = selected.userData is BindingAction;
        bool action = selected.ClassListContains("action");
        horizontal.text = binding || action ? "选择" : "调整";
        enter.text = binding ? "改键" : action ? "确认" : selected.Q(className: "rail") != null ? "下一项" : "切换";
    }

    public void Adjusted(VisualElement row)
    {
        if (selected != row) view.SelectKey(row.name);
        view.Sounds.Tick();
        UpdateStatus();
        readout.text = row.Q<Label>(className: "option-value").text;
        Original(row);
        diagram.MarkDirtyRepaint();
    }

    private void Original(VisualElement row)
    {
        original.text = row.ClassListContains("modified") ? "原设置    " + row.userData : "";
    }

    private void UpdateStatus()
    {
        changes = CountChanges(GameSettings.Current, draft);
        status.text = changes == 0 ? "已应用" : $"{changes} 项待应用";
        status.parent.EnableInClassList("pending", changes > 0);
    }

    internal static float SliderValue(string id, GameSettings data) => id switch
    {
        "master" => data.masterVolume,
        "effects" => data.effectsVolume,
        "ambience" => data.ambienceVolume,
        "music" => data.musicVolume,
        "sensitivity" => data.sensitivity,
        "fov" => data.fieldOfView,
        "scale" => data.hudScale,
        _ => throw new ArgumentOutOfRangeException(nameof(id))
    };

    // Count visible controls, not serialized fields. A resolution is one change, a key swap is two.
    internal static int CountChanges(GameSettings saved, GameSettings draft)
    {
        int count = 0;
        if (saved.width != draft.width || saved.height != draft.height) ++count;
        if (saved.fullscreen != draft.fullscreen) ++count;
        if (saved.qualityLevel != draft.qualityLevel) ++count;
        if (saved.targetFps != draft.targetFps) ++count;
        if (saved.invertY != draft.invertY) ++count;
        if (saved.reducedMotion != draft.reducedMotion) ++count;
        if (saved.subtitles != draft.subtitles) ++count;
        if (saved.hideHints != draft.hideHints) ++count;
        if (!saved.damageColor.Equals(draft.damageColor)) ++count;
        foreach (string id in Sliders)
            if (SliderValue(id, saved) != SliderValue(id, draft)) ++count;
        foreach (var action in Bindings)
            if (saved.Binding(action) != draft.Binding(action)) ++count;
        return count;
    }

    private void FocusRow(VisualElement row)
    {
        selected = row;
        Guide();
        if (highlighted != null) highlighted.RemoveFromClassList("lit");
        if (keyboard != null) keyboard.style.display = DisplayStyle.None;
        original.text = "";
        var key = KeyCode.None;
        bool showKeyboard = false;
        bool action = row.ClassListContains("action");
        if (action)
        {
            title.text = row.Q<Label>(className: "action-label").text;
            readout.text = changes == 0 ? "暂无更改" : $"{changes} 项待应用";
            detail.text = row.name switch
            {
                "reset" when bindingTab => "将移动、射击和装置三组按键一起恢复默认。画面、声音和辅助设置保持不变。",
                "reset" => "恢复全部七组设置，包括按键。确认后仍需选择「应用更改」才会生效。",
                "back" when changes > 0 => "退出前会询问是否放弃更改。要保留调整，请先选择「应用更改」。",
                "back" => "返回上一级菜单。",
                _ when changes == 0 => "没有需要保存的调整。确认后返回上一级菜单。",
                _ => "应用所有分组的更改。调整分辨率或全屏模式后，需要在 15 秒内确认显示正常。"
            };
        }
        else
        {
            title.text = row.Q<Label>(className: "option-name").text;
            readout.text = row.Q<Label>(className: "option-value").text;
            if (row.userData is BindingAction binding)
            {
                key = draft.Binding(binding);
                var saved = GameSettings.Current.Binding(binding);
                if (saved != key) original.text = "原按键    " + HeliosUI.KeyName(saved);
                detail.text = BindingHelp(binding);
                if (keys.TryGetValue(key, out highlighted))
                {
                    showKeyboard = true;
                    keyboard.style.display = DisplayStyle.Flex;
                    highlighted.AddToClassList("lit");
                }
            }
            else
            {
                Original(row);
                detail.text = Description(row.name);
            }
        }
        readout.EnableInClassList("long-key", readout.text.Length > 12);
        bool separateKey = key != KeyCode.None && !showKeyboard && (key < KeyCode.Mouse0 || key > KeyCode.Mouse4);
        readout.EnableInClassList("standalone", separateKey);
        diagram.Show(row.name, key, showKeyboard || action || separateKey);
        diagram.parent.EnableInClassList("summary", action || separateKey);
    }

    private VisualElement Keyboard(VisualElement drawing)
    {
        var keyboard = MenuView.Box(drawing, "pref-keyboard");
        VisualElement Line() => MenuView.Box(keyboard, "keyboard-line");
        void Cap(VisualElement line, KeyCode key, string label, float units = 1)
        {
            var cap = MenuView.Text(line, label, "keyboard-cap");
            cap.style.flexGrow = units;
            keys.Add(key, cap);
        }
        void Letters(VisualElement line, string chars)
        {
            foreach (char letter in chars)
                Cap(line, (KeyCode)char.ToLowerInvariant(letter), letter.ToString());
        }
        var top = Line();
        Cap(top, KeyCode.BackQuote, "~");
        Letters(top, "1234567890");
        var upper = Line();
        Cap(upper, KeyCode.Tab, "Tab", 1.65f);
        Letters(upper, "QWERTYUIOP");
        var home = Line();
        Cap(home, KeyCode.CapsLock, "Caps", 2.05f);
        Letters(home, "ASDFGHJKL");
        var lower = Line();
        Cap(lower, KeyCode.LeftShift, "Shift", 2.5f);
        Letters(lower, "ZXCVBNM,.");
        var bottom = Line();
        Cap(bottom, KeyCode.LeftControl, "Ctrl", 1.7f);
        Cap(bottom, KeyCode.LeftAlt, "Alt", 1.45f);
        Cap(bottom, KeyCode.Space, "空格", 6);
        Cap(bottom, KeyCode.RightAlt, "Alt", 1.45f);
        Cap(bottom, KeyCode.RightControl, "Ctrl", 1.7f);
        return keyboard;
    }

    private string Description(string id) => id switch
    {
        "resolution" => "选择画面尺寸。应用后有 15 秒确认显示效果，超时自动还原。",
        "fullscreen" => "在全屏和窗口之间切换。应用后如看不到画面，等待 15 秒即可还原。",
        "quality" => "调整画面的细节与特效质量。交火时画面卡顿，可尝试降低一档。",
        "framerate" => "限制每秒最多绘制的帧数。降低上限可以减轻显卡负担。",
        "master" => "统一调整游戏内所有声音的响度，保留各类声音之间的比例。",
        "effects" => "调整武器、敌人、脚步和菜单操作音效的响度。",
        "ambience" => "调整场地背景声。适当调低可让脚步声和攻击预警更清楚。",
        "music" => "只调整音乐响度，不影响武器音效和环境声。",
        "sensitivity" => "调整鼠标移动相同距离时的转向幅度。调低后更便于精细瞄准。",
        "invert" => "开启后，鼠标上移时视角向下，下移时视角向上。左右转向保持不变。",
        "fov" => "调整基础垂直视野。增大角度能看到更多周围环境，远处目标看起来会更小。",
        "scale" => "调整战斗界面的显示大小，不改变菜单字号或画面分辨率。",
        "motion" => "减轻移动和开火时的镜头晃动，也会减少图鉴中的自动转动。",
        "subtitles" => "将重要战斗声音同时显示为文字，便于辨别附近的威胁。",
        "guidance" when draft.Binding(BindingAction.Pause) == KeyCode.F1 ||
            draft.TryGetConflict(BindingAction.Pause, KeyCode.F1, out _) =>
            "显示战斗中的操作提示。F1 已绑定其他操作，可在此页开启或关闭提示。",
        "guidance" => "显示战斗中的操作提示。进入战局后也可以按 F1 快速切换。",
        "damage" => "改变受击方向和低生命值警示的颜色。选择与场地背景反差明显的颜色。",
        _ => ""
    };

    internal static string BindingHelp(BindingAction action) => action switch
    {
        BindingAction.MoveForward => "向前移动。同时按住冲刺可快速拉近距离。",
        BindingAction.MoveBackward => "面向目标后退，拉开与近战敌人的距离。",
        BindingAction.MoveLeft => "向左横移，保持准星朝向目标。",
        BindingAction.MoveRight => "向右横移，避开敌人的直线冲撞。",
        BindingAction.Jump => "站立时跳起，越过低矮障碍。",
        BindingAction.Crouch => "按住降低身位，利用矮掩体躲避射击。松开后在上方空间足够时起身。",
        BindingAction.Sprint => "前进时按住加速跑动，快速穿过开阔地带。",
        BindingAction.LeanLeft => "按住从掩体左侧探身，松开回正。",
        BindingAction.LeanRight => "按住从掩体右侧探身，松开回正。",
        BindingAction.ToggleView => "在第一人称与第三人称之间切换。第三人称下还可换肩。",
        BindingAction.SwapShoulder => "将第三人称镜头切到另一侧肩后，便于观察掩体拐角。",
        BindingAction.Fire => "使用当前武器攻击。M6 按住蓄力，松开或蓄满时发射。D8 可按住连挥。",
        BindingAction.Aim => "持枪时按住瞄准。使用 D8 时按住蓄力，松开打出重击。",
        BindingAction.Reload => "用备弹补充当前武器。尽量在掩体后换弹。",
        BindingAction.ChangeWeapon => "在三把主武器之间循环切换。也可滚动鼠标滚轮，或按武器键直接取用。",
        BindingAction.Pulse => "侦测周围敌人，干扰锁定，让盾鳐短暂开甲。",
        BindingAction.Inspect => "近距离检视手中的武器。",
        BindingAction.Primary => "直接切换到棱镜步枪，适合中距离持续射击。",
        BindingAction.Secondary => "直接切换到熔炉霰弹枪，适合近距离交火。",
        BindingAction.Magnetic => "直接切换到 M6 电磁炮。按住开火蓄力，满蓄力可贯穿多个目标。",
        BindingAction.Maul => "取出或收起 D8 振击锤。开火可连挥，按住瞄准蓄力，松开重击。",
        BindingAction.Interact => "在补给柜前补充物资，也可操作升降台和潜水钟。",
        BindingAction.Knife => "在近距离快速挥刀，攻击身前的敌人。",
        BindingAction.Throw => "按住预览落点，松开投出装置。使用 R8 时按下投出，松开后再按一次可提前召回。",
        BindingAction.CycleGear => "轮换携带的投掷装置。也可收回尚未投出的装置，或取消 D8 的重击蓄力。",
        BindingAction.Deploy => "在平地布置 K4 链弧投射器，攻击附近的多个敌人。",
        BindingAction.Guard => "按住举起回涌盾，抵挡来自正面的攻击。松开反击。",
        BindingAction.Pause => "打开暂停菜单。即使另设按键，Esc 也始终保留给暂停菜单。",
        _ => throw new ArgumentOutOfRangeException(nameof(action))
    };

    // A fixed 280 x 200 drawing area inside the detail column. Everything reads from
    // the unsaved draft. No camera, audio source, gameplay object or animation loop.
    private sealed class Diagram : VisualElement
    {
        private static readonly Color Ink = new Color32(11, 20, 27, 255);
        private static readonly Color Steel = new Color32(105, 135, 150, 255);
        private static readonly Color Plate = new Color32(40, 62, 75, 255);
        private static readonly Color Bright = new Color32(242, 243, 234, 255);
        private static readonly Color Active = new Color32(255, 171, 67, 255);
        private static readonly Color Ready = new Color32(98, 226, 214, 255);
        private readonly GameSettings data;
        private string id;
        private KeyCode key;

        public Diagram(GameSettings data)
        {
            this.data = data;
            pickingMode = PickingMode.Ignore;
            AddToClassList("pref-diagram");
            generateVisualContent += ctx => Draw(ctx.painter2D);
        }

        public void Show(string option, KeyCode binding, bool hidden)
        {
            id = option;
            key = binding;
            style.display = hidden ? DisplayStyle.None : DisplayStyle.Flex;
            if (!hidden) MarkDirtyRepaint();
        }

        private void Draw(Painter2D p)
        {
            switch (id)
            {
                case "resolution": case "fullscreen": case "quality": case "framerate": Monitor(p); break;
                case "master": case "effects": case "ambience": case "music": Audio(p); break;
                case "sensitivity": case "invert": Mouse(p, 114); Pointer(p); break;
                case "fov": ViewCone(p); break;
                case "subtitles": case "guidance": Caption(p); break;
                case "motion": case "scale": case "damage": Sight(p); break;
                default: Mouse(p, 140); break;
            }
        }

        private static void Rect(Painter2D p, Color color, float x, float y, float w, float h)
        {
            if (w <= 0 || h <= 0) return;
            p.BeginPath();
            p.MoveTo(new Vector2(x, y));
            p.LineTo(new Vector2(x + w, y));
            p.LineTo(new Vector2(x + w, y + h));
            p.LineTo(new Vector2(x, y + h));
            p.ClosePath();
            p.fillColor = color;
            p.Fill();
        }

        private static void Line(Painter2D p, Color color, float width, float x0, float y0, float x1, float y1)
        {
            p.BeginPath();
            p.MoveTo(new Vector2(x0, y0));
            p.LineTo(new Vector2(x1, y1));
            p.strokeColor = color;
            p.lineWidth = width;
            p.Stroke();
        }

        private static void Arc(Painter2D p, Color color, float width, float x, float y, float radius, float center, float span)
        {
            p.BeginPath();
            for (int i = 0; i <= 24; i++)
            {
                float a = center + span * (i / 24f - .5f);
                var point = new Vector2(x + Mathf.Cos(a) * radius, y + Mathf.Sin(a) * radius);
                if (i == 0) p.MoveTo(point);
                else p.LineTo(point);
            }
            p.strokeColor = color;
            p.lineWidth = width;
            p.Stroke();
        }

        private void Mouse(Painter2D p, float x)
        {
            Vector2 At(float dx, float y) => new Vector2(x + dx, y);
            p.BeginPath();
            p.MoveTo(At(0, 7));
            p.BezierCurveTo(At(51, 7), At(56, 29), At(55, 83));
            p.BezierCurveTo(At(54, 134), At(76, 193), At(0, 193));
            p.BezierCurveTo(At(-76, 193), At(-54, 134), At(-55, 83));
            p.BezierCurveTo(At(-56, 29), At(-51, 7), At(0, 7));
            p.ClosePath();
            p.fillColor = Plate;
            p.Fill();
            p.lineWidth = 2;
            p.strokeColor = Steel;
            p.Stroke();

            // Independent shell halves and scroll wheel, picked by the current binding.
            for (int side = -1; side <= 1; side += 2)
            {
                p.BeginPath();
                p.MoveTo(At(2 * side, 11));
                p.BezierCurveTo(At(48 * side, 11), At(51 * side, 33), At(51 * side, 81));
                p.LineTo(At(16 * side, 88));
                p.LineTo(At(2 * side, 75));
                p.ClosePath();
                p.fillColor = key == (side < 0 ? KeyCode.Mouse0 : KeyCode.Mouse1) ? Active : Steel;
                p.Fill();
                Line(p, Ink, 3, x + 13 * side, 93, x + 53 * side, 85);
                Line(p, Ink, 2, x + 47 * side, 92, x + 42 * side, 154);
            }
            Rect(p, Ink, x - 10, 31, 20, 43);
            Rect(p, key == KeyCode.Mouse2 ? Active : Bright, x - 6, 35, 12, 35);
            for (int i = 39; i < 68; i += 6) Rect(p, Ink, x - 5, i, 10, 2);
            Rect(p, key == KeyCode.Mouse4 ? Active : Steel, x - 64, 68, 7, 25);
            Rect(p, key == KeyCode.Mouse3 ? Active : Steel, x - 64, 97, 7, 25);
        }

        private void Pointer(Painter2D p)
        {
            float sign = id == "invert" && data.invertY ? 1 : -1;
            float half = id == "invert" ? 56 : 20 + 13 * data.sensitivity;
            float tip = 100 + sign * half;
            Line(p, Active, 4, 219, 100 - sign * half, 219, tip);
            Line(p, Active, 4, 220, tip, 205, tip - 16 * sign);
            Line(p, Active, 4, 218, tip, 233, tip - 16 * sign);
        }

        private void Monitor(Painter2D p)
        {
            float aspect = data.width / (float)Mathf.Max(1, data.height);
            float w = Mathf.Min(248, 132 * aspect);
            float h = w / Mathf.Max(.1f, aspect);
            float x = 140 - w * .5f, y = 89 - h * .5f;
            Rect(p, Steel, x - 6, y - 6, w + 12, h + 12);
            Rect(p, Ink, x, y, w, h);
            Rect(p, Steel, 128, y + h + 6, 24, 16);
            Rect(p, Steel, 98, y + h + 22, 84, 4);
            if (data.fullscreen)
            {
                for (int horizontal = 0; horizontal <= 1; horizontal++)
                for (int vertical = 0; vertical <= 1; vertical++)
                {
                    float left = x + 6 + horizontal * (w - 12), top = y + 6 + vertical * (h - 12);
                    Line(p, Ready, 4, left, top, left + (1 - 2 * horizontal) * Mathf.Min(18, w / 4), top);
                    Line(p, Ready, 4, left, top, left, top + (1 - 2 * vertical) * Mathf.Min(18, h / 4));
                }
            }
            else
            {
                Rect(p, Plate, x + w * .1f, y + h * .1f, w * .8f, h * .8f);
                Rect(p, Ready, x + w * .1f, y + h * .1f, w * .8f, 8);
            }
        }

        private void Audio(Painter2D p)
        {
            float volume = SliderValue(id, data);
            Rect(p, Bright, 67, 64, 22, 42);
            p.BeginPath();
            p.MoveTo(new Vector2(92, 64));
            p.LineTo(new Vector2(130, 34));
            p.LineTo(new Vector2(130, 136));
            p.LineTo(new Vector2(92, 106));
            p.ClosePath();
            p.fillColor = Bright;
            p.Fill();
            for (int i = 0; i < 3; ++i)
                Arc(p, volume > i / 3f ? Ready : Plate, 6, 126, 85, 34 + i * 23, 0, 1.6f);
            if (volume <= 0) Line(p, Active, 6, 80, 145, 193, 25);
            Rect(p, Plate, 21, 163, 238, 10);
            Rect(p, Ready, 21, 163, 238 * volume, 10);
            for (int i = 1; i < 20; i++) Rect(p, Ink, 20 + i * 11.9f, 163, 2, 10);
        }

        private void ViewCone(Painter2D p)
        {
            float fov = data.fieldOfView * Mathf.Deg2Rad;
            const float radius = 111;
            Rect(p, Steel, 37, 88, 39, 24);
            Rect(p, Ready, 78, 84, 9, 32);
            for (int side = -1; side <= 1; side += 2)
            {
                float limit = 50 * Mathf.Deg2Rad;
                Line(p, Plate, 2, 92, 100, 92 + radius * Mathf.Cos(limit), 100 + side * radius * Mathf.Sin(limit));
                Line(p, Active, 3, 92, 100, 92 + radius * Mathf.Cos(fov * .5f), 100 + side * radius * Mathf.Sin(fov * .5f));
            }
            Arc(p, Steel, 2, 92, 100, radius, 0, 100 * Mathf.Deg2Rad);
            Arc(p, Active, 5, 92, 100, radius, 0, fov);
        }

        private void Sight(Painter2D p)
        {
            float size = id == "scale" ? data.hudScale : 1;
            if (id == "motion" && !data.reducedMotion)
            {
                Line(p, Steel, 3, 70, 108, 92, 86);
                Line(p, Steel, 3, 188, 114, 210, 92);
            }
            for (int side = -1; side <= 1; side += 2)
            {
                Line(p, Bright, 3 * size, 140 + side * 12 * size, 100, 140 + side * 34 * size, 100);
                Line(p, Bright, 3 * size, 140, 100 + side * 12 * size, 140, 100 + side * 34 * size);
            }
            Rect(p, Ready, 140 - 3 * size, 100 - 3 * size, 6 * size, 6 * size);
            if (id == "damage") Arc(p, data.damageColor, 8, 140, 100, 77, -Mathf.PI / 2, .8f);
        }

        private void Caption(Painter2D p)
        {
            bool enabled = id == "guidance" ? !data.hideHints : data.subtitles;
            Rect(p, Plate, 27, 42, 226, 116);
            Rect(p, Ink, 30, 45, 220, 110);
            var ink = enabled ? Ready : Steel;
            if (id == "guidance")
            {
                Rect(p, ink, 52, 81, 38, 38);
                Rect(p, ink, 102, 87, 123, 7);
                Rect(p, ink, 102, 106, 88, 7);
            }
            else
            {
                Rect(p, ink, 58, 81, 92, 9);
                Rect(p, ink, 160, 81, 60, 9);
                Rect(p, ink, 58, 110, 43, 9);
                Rect(p, ink, 111, 110, 109, 9);
            }
            if (!enabled) Line(p, Active, 5, 67, 174, 213, 26);
        }
    }
}

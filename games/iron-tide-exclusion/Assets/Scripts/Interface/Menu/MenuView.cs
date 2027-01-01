using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

// One keyboard selection model for the main rail, preference controls and modal actions.
internal sealed class MenuView : IDisposable
{
    private sealed class Choice
    {
        public VisualElement element;
        public Action press;
        public Action<int> adjust;
        public string hint;
    }

    private readonly GameObject host;
    public readonly MenuFoley Sounds;
    private readonly PanelSettings panel;
    private readonly List<Choice> rows = new List<Choice>();
    private readonly List<Choice> dialog = new List<Choice>();
    private int current, modalCurrent;
    private VisualElement modal, lane, legend;
    private bool bench;
    private Label info, instruction;
    public readonly VisualElement Root;
    public VisualElement Body { get; private set; }
    public VisualElement Lane => lane;
    public event Action<VisualElement> SelectionChanged;
    public bool InDialog => modal != null;
    public bool Visible => Root.style.display.value != DisplayStyle.None;
    public string Selected => Choices.Count == 0 ? "" : Choices[Current].element.name;
    private List<Choice> Choices => InDialog ? dialog : rows;
    private int Current => InDialog ? modalCurrent : current;

    public MenuView(Transform parent)
    {
        panel = HeliosUI.CreatePanel(100);
        host = new GameObject("Helios Menu Surface");
        host.SetActive(false);
        Sounds=new MenuFoley(host);
        host.transform.SetParent(parent, false);
        var document = host.AddComponent<UIDocument>();
        document.panelSettings = panel;
        host.SetActive(true);
        Root = document.rootVisualElement;
        Root.name = "helios-menu";
        Root.AddToClassList("helios-menu");
        var style = Resources.Load<StyleSheet>("HeliosMenu");
        if (!style || !panel.themeStyleSheet) throw new InvalidOperationException("Missing Helios runtime menu styles.");
        Root.styleSheets.Add(style);
        var skin=Resources.Load<StyleSheet>("FrontEnd");
        if(!skin) throw new InvalidOperationException("Missing front end style sheet.");
        Root.styleSheets.Add(skin);
        HeliosUI.ApplyFont(Root);
    }

    public void Dispose()
    {
        if (host) host.SetActive(false);
        if (host) UnityEngine.Object.Destroy(host);
        if (panel) UnityEngine.Object.Destroy(panel);
    }

    public void Hide()
    {
        SelectionChanged = null;
        Dismiss();
        Root.style.display = DisplayStyle.None;
        Root.Clear();
        rows.Clear();
        Body = lane = legend = null;
        info = instruction = null;
    }

    public void Build(string title, string eyebrow, bool wide = false, bool hero = false, bool inspecting = false)
    {
        Hide();
        Root.style.display = DisplayStyle.Flex;
        current = -1;
        bench=inspecting;
        if(hero || wide)Root.Add(new MenuBackdrop(hero));
        Root.Add(new MenuVeil(wide,hero,inspecting));
        lane = Box(Root, "menu-lane");
        lane.EnableInClassList("wide", wide);
        lane.EnableInClassList("title-page",hero);
        if(inspecting)
        {
            lane.AddToClassList("on-bench");
            lane.style.left=Length.Percent(5.6f);
            lane.style.width=Length.Percent(22.8f);
            lane.style.minWidth=241f;
            lane.style.maxWidth=302f;
        }
        var head = Box(lane, "menu-head");
        head.EnableInClassList("hero", hero);
        var caption = Text(head, title, "menu-title");
        caption.name = "menu-heading";
        if(hero) caption.Add(new TideTitle());
        Text(head, eyebrow, "menu-subtitle");
        Body = Box(lane, "menu-body");
        info = Text(lane, "", "menu-hint");
        info.name = "menu-hint";
        instruction = Text(lane, "方向键 选择      Enter 确认      Esc 返回", "menu-keys");
    }

    public void Guide(string text) { if (instruction != null) instruction.text = text; }

    public void Hotkeys(params (string key,string action)[] bindings)
    {
        instruction.style.display=DisplayStyle.None;
        legend?.RemoveFromHierarchy();
        legend=Box(lane,"key-list");
        legend.pickingMode=PickingMode.Ignore;
        foreach(var input in bindings)
        {
            Text(legend,input.key,"key-mark");
            Text(legend,input.action,"key-meaning");
        }
    }
    public void Note(string message, bool error = false)
    {
        if (info == null) return;
        info.text = message ?? "";
        info.EnableInClassList("error", error);
    }

    public static VisualElement Box(VisualElement parent, string cls)
    {
        var child = new VisualElement();
        child.AddToClassList(cls);
        parent.Add(child);
        return child;
    }

    public static Label Text(VisualElement parent, string value, string cls)
    {
        var label = new Label(value) { pickingMode = PickingMode.Ignore, focusable = false };
        label.AddToClassList(cls);
        HeliosUI.ApplyFont(label);
        parent.Add(label);
        return label;
    }

    public static Button Button(VisualElement parent, string key, string cls, Action onClick)
    {
        var button = new Button { name = key, focusable = false, tabIndex = -1 };
        button.AddToClassList(cls);
        if (onClick != null) button.clicked += onClick;
        parent.Add(button);
        return button;
    }

    public void Command(string key, string title, Action press, string hint = "", string suffix = "", bool enabled = true)
    {
        void Invoke() {if(key!="inspect" && key!="rack" && key!="cycle-model") Sounds.Press();press?.Invoke();}
        var button = Button(Body, key, "command", Invoke);
        if(bench) button.Add(new CommandCursor());
        else
        {
            button.Add(new FleetIcon(key));
            button.AddToClassList("nav-command");
            button.AddToClassList("nav-"+key);
        }
        Text(button, title, "command-label");
        if (suffix.Length > 0) Text(button, suffix, "command-meta");
        if(!bench)
        {
            var arrow=new FleetIcon("forward");
            arrow.AddToClassList("nav-arrow");
            button.Add(arrow);
        }
        if (!enabled)
        {
            button.SetEnabled(false);
            button.AddToClassList("locked");
            return;
        }
        Register(button, Invoke, hint);
    }

    public void Register(VisualElement item, Action press, string hint = "", Action<int> adjust = null)
    {
        var owner = Choices;
        int index = owner.Count;
        owner.Add(new Choice { element = item, press = press, hint = hint, adjust = adjust });
        // Layout changes, dialogs and window focus may put the stationary
        // cursor over a different command. Only real input moves selection.
        void Hover()
        {
            if (owner == Choices && index < owner.Count && owner[index].element == item) Select(index);
        }
        item.RegisterCallback<PointerMoveEvent>(e =>
        {
            if(e.deltaPosition.sqrMagnitude>0f && e.pressedButtons==0) Hover();
        });
        item.RegisterCallback<PointerDownEvent>(e => { if(e.button==0)Hover(); },TrickleDown.TrickleDown);
        if (owner.Count == 1) Select(0);
    }

    private void Select(int index)
    {
        var choices = Choices;
        if (index < 0 || index >= choices.Count || index == Current) return;
        if (Current >= 0 && Current < choices.Count)
        {
            choices[Current].element.RemoveFromClassList("chosen");
            Sounds.Tick();
        }
        if (InDialog) modalCurrent = index;
        else current = index;
        choices[index].element.AddToClassList("chosen");
        if (!InDialog)
        {
            Note(choices[index].hint);
            SelectionChanged?.Invoke(choices[index].element);
        }
    }

    public bool SelectKey(string key)
    {
        int index = Choices.FindIndex(item => item.element.name == key);
        if (index < 0) return false;
        Select(index);
        return true;
    }

    public void Move(int amount)
    {
        if (Choices.Count != 0) Select((Current + amount + Choices.Count) % Choices.Count);
    }

    public void Change(int amount)
    {
        if (Choices.Count == 0) return;
        if (Choices[Current].adjust != null) Choices[Current].adjust(amount);
        else Move(amount);
    }

    public void Activate()
    {
        if (Choices.Count != 0) Choices[Current].press?.Invoke();
    }

    public Label Prompt(string title, string message, string accept, Action yes, Action no,
        string cancel = "取消", bool warning = true)
    {
        Dismiss();
        modalCurrent = -1;
        modal = Box(Root, "scrim");
        modal.name = "modal";
        var box = Box(modal, "dialog");
        box.EnableInClassList("danger", warning);
        var line=Box(box,"dialog-strip");
        line.Add(new FleetIcon(warning?"warning":"shield"));
        Text(line, title, "dialog-title");
        var detail = Text(box, message, "dialog-copy");
        var actions = Box(box, "dialog-actions");
        void Add(string key, string text, Action action)
        {
            var button = Button(actions, key, "action", action);
            Text(button, text, "action-label");
            button.AddToClassList(key);
            Register(button, action);
        }
        Add("cancel", cancel, no);
        if (yes != null) Add("confirm", accept, yes);
        return detail;
    }

    public void Dismiss()
    {
        if (modal != null) modal.RemoveFromHierarchy();
        modal = null;
        dialog.Clear();
        modalCurrent = -1;
    }
}

using UnityEngine;
using UnityEngine.UIElements;

// The catalogue and the rack share a lens, not gameplay controls. The keys
// on these screens therefore stay the same when a combat binding changes.
internal static class InspectionControls
{
    internal static bool OnModel(Vector2 cursor,float width,float height,Rect root,Rect rail)
    {
        if(width<=0 || height<=0 || !(root.width>0 && rail.width>0) ||
            cursor.x<0 || cursor.y<0 || cursor.x>=width || cursor.y>=height)return false;
        return root.xMin+cursor.x/width*root.width>rail.xMax+8;
    }

    internal static int Adjacent(int item,int count,int step)=>(item+count+step)%count;

    // The last two equipment entries divide their row equally. Preserve the
    // outside column when moving down from the right-hand item above them.
    internal static int Vertical(int item,int count,int direction)
    {
        int start=item/3*3+direction*3;
        if(start<0)return -1;
        if(start>=count)return count;
        int column=item%3;
        if(direction<0 && item==count-1 && count%3==2)column=2;
        return Mathf.Min(start+column,count-1);
    }

    internal static string WeaponNeighbor(string key,int current,int step)
    {
        if(key.StartsWith("weapon-slot-",System.StringComparison.Ordinal))
            return step<0?"rack":"cycle-model";
        if((key=="cycle-model" && step<0) || (key=="rack" && step>0))return "weapon-slot-"+current;
        return null;
    }

    internal static string GuideNeighbor(string key,int page,int item,int count,int step)
    {
        string tab=page==2?"exhibit-foes":page==1?"exhibit-kit":"exhibit-suit";
        string prefix=page==2?"threat":"gear";
        if(item>=0)
        {
            int next=Vertical(item,count,step);
            return next<0?prefix+(item==0?"-prev":"-next"):
                next==count?"exhibit-reset":prefix+"-slot-"+next;
        }
        if(key=="exhibit-suit" || key=="exhibit-kit" || key=="exhibit-foes")
            return step<0?"exhibit-close":page==0?"exhibit-reset":prefix+"-prev";
        if(key=="exhibit-close" && step>0)return tab;
        if(key=="exhibit-reset" && step<0)return page==0?tab:prefix+"-slot-"+(count-1);
        if(key==prefix+"-prev" || key==prefix+"-next")
            return step<0?tab:prefix+"-slot-"+(key==prefix+"-prev"?0:2);
        return null;
    }

    internal static string ShortTitle(string title)
    {
        int space=title.IndexOf(' ');
        string name=space<0?title:title.Substring(space+1);
        return name=="链弧投射器"?"投射器":name;
    }
}

public sealed partial class ProductMenuController
{
    private bool OnModel(Vector2 cursor)=>InspectionControls.OnModel(cursor,Screen.width,Screen.height,
        view.Root.worldBound,view.Lane.worldBound);

    private bool MoveInspectionFocus()
    {
        // WASD belongs to the lens. Only the explicit arrow keys move focus.
        int direction=Navigate(KeyCode.UpArrow,KeyCode.UpArrow)?-1:Navigate(KeyCode.DownArrow,KeyCode.DownArrow)?1:0;
        if(direction==0)return false;
        string key=exhibit==null?InspectionControls.WeaponNeighbor(view.Selected,bench.Slot,direction):
            InspectionControls.GuideNeighbor(view.Selected,exhibit.Section,catalogFocus,
                exhibit.InspectingGear?GearSpecimen.Guide.Length:ThreatSpecimen.Guide.Length,direction);
        if(key==null || !view.SelectKey(key))view.Move(direction);
        return true;
    }

    private void InspectionSkin(StyleSheet skin,bool weapon)
    {
        var lane=view.Lane;
        lane.AddToClassList("archive");
        lane.AddToClassList(weapon?"arsenal":"exhibit");
        lane.styleSheets.Add(skin);
        lane.RegisterCallback<GeometryChangedEvent>(evt=>lane.EnableInClassList("compact",evt.newRect.width<278f));
        lane.RegisterCallback<PointerEnterEvent>(evt=>
        {
            if(heldModel || panModel)evt.StopPropagation();
        },TrickleDown.TrickleDown);

        // Keep the stage entirely free of overlay controls. Only the left
        // rail receives pointer events, including at 4:3 and 21:9.
        var head=lane.Q<VisualElement>(className:"menu-head");
        var rule=MenuView.Box(head,"archive-rule");
        MenuView.Box(rule,"archive-tick");
        var keys=lane.Q<Label>(className:"menu-keys");
        var strip=new VisualElement {pickingMode=PickingMode.Ignore};
        strip.AddToClassList("lens-legend");
        lane.Insert(lane.IndexOf(keys),strip);
        var mouse=MenuView.Box(strip,"lens-line");
        void Mouse(ExhibitMark.Symbol sign,string text)
        {
            var cell=MenuView.Box(mouse,"lens-mouse");
            cell.Add(new ExhibitMark(sign));
            MenuView.Text(cell,text,"lens-action");
        }
        Mouse(ExhibitMark.Symbol.Rotate,"左拖旋转");
        Mouse(ExhibitMark.Symbol.Pan,"右拖平移");
        Mouse(ExhibitMark.Symbol.Zoom,"滚轮缩放");
        var keyboard=MenuView.Box(strip,"lens-line");
        void Shortcut(string key,string action)
        {
            var cell=MenuView.Box(keyboard,"lens-pair");
            MenuView.Text(cell,key,"lens-key");
            MenuView.Text(cell,action,"lens-action");
        }
        Shortcut("WASD",weapon?"转动":"调整");
        Shortcut("Q/E",weapon?"翻转":"俯仰");
        Shortcut("-/+", "缩放");
    }

    private Button LensCommand(string key,string title,System.Action press,string hint,string suffix,
                               ExhibitMark.Symbol icon)
    {
        view.Command(key,title,press,hint,suffix);
        var button=view.Body.Q<Button>(key);
        button.Insert(0,new ExhibitMark(icon));
        return button;
    }
}

// Stroked marks use the rail's current foreground, including dark ink on
// amber focus. Keeping the geometry local avoids icon fonts and texture loads.
internal sealed class ExhibitMark:VisualElement
{
    internal enum Symbol { Suit,Kit,Threat,Orbit,Helmet,Supply,Target,Detail,Rotate,Pan,Zoom,
        Back,Reset,Cycle,Prism,Caldera,Magnet,Maul }
    private readonly Symbol icon;
    internal ExhibitMark(Symbol symbol)
    {
        icon=symbol;
        pickingMode=PickingMode.Ignore;
        AddToClassList("archive-mark");
        if((int)icon>=(int)Symbol.Prism)AddToClassList("gun-profile");
        generateVisualContent+=Draw;
    }

    private void Draw(MeshGenerationContext context)
    {
        var p=context.painter2D;
        Color ink=resolvedStyle.color;
        void Line(float x,float y,float u,float v,float width=1.7f)=>HudInk.Stroke(p,x,y,u,v,ink,width);
        void Bar(float x,float y,float w,float h)=>HudInk.Bar(p,x,y,w,h,ink);
        void Ring(float x,float y,float r)=>HudInk.Arc(p,x,y,r,0,Mathf.PI*2,ink,1.7f);
        void Arrow(float x,float y,int side)
        {
            Line(x+side*4,y-4,x,y);
            Line(x,y,x+side*4,y+4);
        }
        switch(icon)
        {
            case Symbol.Suit:
                Line(4,7,8,4);Line(8,4,12,7);Line(12,7,16,4);Line(16,4,20,7);
                Line(4,7,6,18);Line(6,18,12,21);Line(12,21,18,18);Line(18,18,20,7);
                Line(8,11,16,11);Line(8,15,16,15);
                break;
            case Symbol.Kit:
                Line(3,7,21,7);Line(3,6,3,19);Line(21,6,21,19);Line(2,19,22,19);
                Line(8,7,8,4);Line(7,4,17,4);Line(16,4,16,7);Line(3,12,21,12);
                Bar(7,10,2,5);Bar(15,10,2,5);
                break;
            case Symbol.Threat:
                Line(2,20,12,3);Line(12,3,22,20);Line(2,20,22,20);
                Bar(11,9,2,5);Bar(11,16,2,2);
                break;
            case Symbol.Orbit:
                Line(3,8,3,3);Line(3,3,8,3);Line(16,3,21,3);Line(21,3,21,8);
                Line(3,16,3,21);Line(3,21,8,21);Line(16,21,21,21);Line(21,21,21,16);
                Ring(12,12,4);
                break;
            case Symbol.Helmet:
                HudInk.Arc(p,12,11,8,Mathf.PI,Mathf.PI,ink,1.8f);
                Line(4,11,6,18);Line(6,18,12,21);Line(12,21,18,18);Line(18,18,20,11);
                Bar(6,10,12,3);Bar(10,16,4,2);
                break;
            case Symbol.Supply:
                Bar(4,6,3,13);Bar(17,6,3,13);Line(9,4,15,4);
                Line(9,3,9,21);Line(15,3,15,21);Line(9,20,15,20);Bar(11,9,2,6);
                break;
            case Symbol.Target:
                Ring(12,12,7);Line(12,2,12,8);Line(12,16,12,22);Line(2,12,8,12);
                Line(16,12,22,12);Bar(11,11,2,2);
                break;
            case Symbol.Detail:
                Ring(10,10,6);Line(14,14,21,21,2.7f);Line(7,10,13,10);Line(10,7,10,13);
                break;
            case Symbol.Rotate:case Symbol.Pan:case Symbol.Zoom:
                HudInk.Arc(p,12,9,7,Mathf.PI,Mathf.PI,ink,1.6f);
                HudInk.Arc(p,12,15,7,0,Mathf.PI,ink,1.6f);
                Line(5,9,5,15);Line(19,9,19,15);
                if(icon==Symbol.Zoom)Bar(10.5f,5,3,7);
                else
                {
                    Line(12,2,12,11);Line(5,11,19,11);
                    Bar(icon==Symbol.Rotate?7:13.5f,5,3.5f,4.5f);
                }
                break;
            case Symbol.Back:
                Arrow(3,12,1);Line(3,12,19,12);Line(19,12,19,6);
                break;
            case Symbol.Reset:
                HudInk.Arc(p,12,12,8,-2.58f,5.69f,ink,1.8f);
                Line(5,3,5,9);Line(5,9,11,9);
                break;
            case Symbol.Cycle:
                Line(3,8,20,8);Arrow(20,8,-1);Line(21,16,4,16);Arrow(4,16,1);
                break;
            case Symbol.Prism:
                Line(3,10,19,10,3);Line(4,17,19,11,3);Bar(2,9,3,10);Bar(18,8,24,8);
                Bar(23,5,9,3);Line(21,15,18,22,4);Line(31,15,34,22,5);
                Bar(43,9,11,6);Bar(54,10,7,2);Bar(60,9,3,4);
                break;
            case Symbol.Maul:
                Line(6,20,40,10,4);Line(3,18,6,23,4);Line(19,14,20,18,2);
                Bar(43,3,12,16);Bar(40,5,3,12);Bar(55,7,4,9);
                Line(44,20,54,20,2);Ring(49,11,3);
                break;
            case Symbol.Caldera:
                Line(3,17,18,11,6);Bar(18,8,14,7);Line(18,13,24,21,4);
                Bar(30,8,31,3);Bar(32,12,25,2);Bar(35,14,13,4);Bar(55,5,3,3);
                break;
            case Symbol.Magnet:
                Bar(2,7,9,11);Bar(12,8,15,8);Bar(19,4,7,3);Line(17,15,14,22,5);
                Bar(26,15,8,6);Bar(28,6,11,11);Bar(40,7,21,3);Bar(40,13,21,3);
                Bar(58,5,4,13);Bar(48,5,2,13);
                break;
        }
    }
}

using UnityEngine;
using UnityEngine.UIElements;

internal sealed class MenuVeil : VisualElement
{
    private readonly bool wide,hero,bench;
    private static readonly float[] Narrow={0,266,480,606,796,1024};
    private static readonly float[] Wide={0,520,860,976,1160,1378};
    private static readonly float[] Title={0,149,366,481,605,811};
    private static readonly float[] Equipment={0,175,314,366,424,525};
    private static readonly byte[] Density={248,242,229,187,79,0};
    private static readonly byte[] Unlit={85,69,48,37,18,0};
    public MenuVeil(bool settings,bool main,bool inspecting)
    {
        wide=settings;
        hero=main;
        bench=inspecting;
        pickingMode=PickingMode.Ignore;
        AddToClassList("menu-veil");
        generateVisualContent+=Paint;
    }

    private void Paint(MeshGenerationContext context)
    {
        float h=contentRect.height;
        if(h<=0 || contentRect.width<=0)return;
        var stops=bench?Equipment:wide?Wide:hero?Title:Narrow;
        var mesh=context.Allocate(stops.Length*2,(stops.Length-1)*6);
        for(int i=0;i<stops.Length;++i)
        {
            float x=stops[i];
            if(bench)x*=Mathf.Lerp(.86f,1.08f,Mathf.InverseLerp(1170f,1620f,contentRect.width));
            byte alpha=(hero?Unlit:Density)[i];
            mesh.SetNextVertex(new Vertex {position=new Vector3(x,0,Vertex.nearZ),tint=new Color32(6,16,23,alpha)});
            mesh.SetNextVertex(new Vertex {position=new Vector3(x,h,Vertex.nearZ),tint=new Color32(3,9,14,alpha)});
            if(i==0)continue;
            ushort first=(ushort)((i-1)*2);
            mesh.SetNextIndex(first);
            mesh.SetNextIndex((ushort)(first+2));
            mesh.SetNextIndex((ushort)(first+1));
            mesh.SetNextIndex((ushort)(first+1));
            mesh.SetNextIndex((ushort)(first+2));
            mesh.SetNextIndex((ushort)(first+3));
        }
    }
}

// The four glyphs share an 82 unit grid with open joints for small displays.
internal sealed class TideTitle : VisualElement
{
    public TideTitle()
    {
        AddToClassList("stencil");
        pickingMode=PickingMode.Ignore;
        generateVisualContent+=Stamp;
    }
    private void Stamp(MeshGenerationContext context)
    {
        var p=context.painter2D;
        p.fillColor=new Color32(245,244,231,255);
        float origin=0,scale=contentRect.width/370;
        Vector2 Point(float x,float y)=>new Vector2((origin+x+(82-y)*.057f)*scale,(y+2)*scale);
        void Cut(params float[] points)
        {
            p.BeginPath();
            p.MoveTo(Point(points[0],points[1]));
            for(int i=2;i<points.Length;i+=2)p.LineTo(Point(points[i],points[i+1]));
            p.ClosePath();
            p.Fill();
        }
        void Bar(float x,float y,float w,float h)=>Cut(x,y,x+w,y,x+w,y+h,x,y+h);
        // 铁
        Cut(9,0,20,0,17,7,32,7,32,16,13,16,9,24,0,24);
        Bar(5,26,25,9);Bar(0,42,32,9);
        Cut(12,32,22,32,22,64,31,59,31,70,15,80,12,77);
        Cut(39,4,49,4,47,13,79,13,79,23,44,23,41,31,31,31);
        Bar(53,0,11,41);Bar(33,36,48,10);
        Cut(53,45,64,45,57,62,44,79,29,79,46,60);
        Cut(62,51,69,51,83,79,71,79,58,60);
        // 潮
        origin=94;
        Cut(1,1,16,8,16,19,1,12);Cut(0,24,15,31,15,42,0,35);
        Cut(9,48,18,48,10,79,0,79);
        Bar(19,8,33,8);Bar(31,0,9,21);
        Bar(20,20,31,8);Bar(20,28,8,24);Bar(43,28,8,24);
        Bar(28,32,15,7);Bar(20,43,31,8);Bar(31,52,9,28);Bar(17,57,35,8);
        Cut(55,3,82,3,82,75,77,80,64,80,63,71,73,71,73,12,64,12,64,51,59,80,49,80,55,51);
        Bar(62,24,12,8);Bar(62,45,12,8);
        // 禁
        origin=188;
        for(int i=0;i<2;++i)
        {
            int x=i*42;
            Bar(x+1,8,38,8);Bar(x+16,0,9,38);
            Cut(x+14,16,x+21,16,x+13,28,x,37,x,27);
            Cut(x+24,17,x+29,17,x+39,26,x+39,36,x+24,24);
        }
        Bar(8,40,65,8);Bar(1,53,79,8);
        Cut(36,60,46,60,46,76,42,80,27,80,25,72,36,72);
        Cut(15,64,26,64,13,79,0,79);Cut(54,64,66,64,81,79,67,79);
        // 区
        origin=282;
        Cut(0,3,79,3,79,13,11,13,11,70,81,70,81,80,0,80);
        Cut(20,19,35,19,74,65,59,65);
        p.fillColor=new Color32(255,162,47,255);
        Cut(58,18,73,18,33,65,17,65);
    }
}

internal sealed class CommandCursor : VisualElement
{
    public CommandCursor()
    {
        AddToClassList("command-cursor");
        pickingMode=PickingMode.Ignore;
        generateVisualContent+=ctx=>
        {
            var p=ctx.painter2D;
            p.fillColor=new Color32(241,164,76,255);
            p.BeginPath();
            p.MoveTo(new Vector2(0,3));p.LineTo(new Vector2(6,3));
            p.LineTo(new Vector2(6,21));p.LineTo(new Vector2(0,27));p.ClosePath();p.Fill();
        };
    }
}

internal sealed class MenuChevron : VisualElement
{
    public MenuChevron(bool left = false)
    {
        AddToClassList("menu-chevron");
        pickingMode = PickingMode.Ignore;
        generateVisualContent += context =>
        {
            var p = context.painter2D;
            p.strokeColor = resolvedStyle.color;
            p.lineWidth = 2;
            float sign = left ? -1 : 1;
            p.BeginPath();
            p.MoveTo(new Vector2(9 - 3.5f * sign, 3));
            p.LineTo(new Vector2(9 + 3.5f * sign, 10));
            p.LineTo(new Vector2(9 - 3.5f * sign, 17));
            p.Stroke();
        };
    }
}

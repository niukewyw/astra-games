using UnityEngine;
using UnityEngine.UIElements;

/// <summary>Resolution-independent station marks shared by the tracker and visor.</summary>
internal static class HudInk
{
    internal static readonly Color Cyan = new Color32(98,226,214,255);
    internal static readonly Color Orange = new Color32(255,171,67,255);
    internal static readonly Color Coral = new Color32(255,96,70,255);
    internal static readonly Color Ice = new Color32(242,243,234,255);
    internal static readonly Color Muted = new Color32(202,216,218,255);
    internal static readonly Color Ink = new Color32(11,20,27,255);
    internal static readonly Color Negative = new Color32(5,12,17,231);
    internal static readonly Color Edge = new Color32(134,161,171,139);
    // Keep custom damage colours. Only the original default red gets the
    // brighter tone used by the other hazard indicators.
    internal static Color DangerInk
    {
        get
        {
            var custom=GameSettings.Current.damageColor;
            return custom==new Color(.95f,.15f,.08f,1f)?Coral:custom;
        }
    }
    internal static VisualElement Area(VisualElement parent,float x,float y,float w,float h,string name="")
    {
        var node = new VisualElement { name=name,pickingMode=PickingMode.Ignore };
        Anchor(parent,node,x,y,w,h);
        return node;
    }
    internal static void Anchor(VisualElement parent,VisualElement node,float x,float y,float w,float h)
    {
        node.style.position = Position.Absolute;
        if(x<0) node.style.right=-x; else node.style.left=x;
        if(y<0) node.style.bottom=-y; else node.style.top=y;
        node.style.width=w; node.style.height=h;
        parent.Add(node);
    }
    internal static Label Text(VisualElement parent,float x,float y,float w,float h,string text,float size,Color color,
        TextAnchor anchor=TextAnchor.MiddleLeft,bool bold=false)
    {
        var label = new Label(text) { pickingMode=PickingMode.Ignore };
        Anchor(parent,label,x,y,w,h);
        label.style.fontSize=size;
        label.style.color=color;
        label.style.unityTextAlign=anchor;
        label.style.textShadow=new TextShadow{color=new Color(0,0,0,.93f),blurRadius=2.7f,offset=new Vector2(.65f,1.4f)};
        label.style.whiteSpace=WhiteSpace.NoWrap;
        label.style.paddingLeft=label.style.paddingTop=label.style.paddingRight=label.style.paddingBottom=0;
        label.style.marginLeft=label.style.marginTop=label.style.marginRight=label.style.marginBottom=0;
        label.style.unityFontStyleAndWeight=bold?FontStyle.Bold:FontStyle.Normal;
        return label;
    }
    internal static void Show(VisualElement item,bool on)
    {
        var target = on ? DisplayStyle.Flex : DisplayStyle.None;
        if (item.style.display.keyword == StyleKeyword.Null || item.style.display.value!=target) item.style.display=target;
    }
    internal static void Move(VisualElement t,float x,float y)
    {
        t.style.translate = new Translate(Mathf.Round(x),Mathf.Round(y));
    }
    /// <summary>Soft edge shade behind the instruments. No borders or solid box over the world.</summary>
    internal static void Shade(MeshGenerationContext ctx,float left,float top,float w,float h,float darkness=.68f,
        float leftFall=.13f,float rightFall=.2f)
    {
        if(!(w>1f&&h>1f))return;
        var data=ctx.Allocate(16,54);
        for(int y=0;y<4;y++)
        for(int x=0;x<4;x++)
        {
            bool edge=x==0||x==3||y==0||y==3;
            float px=x==0?0:x==1?leftFall:x==2?1-rightFall:1;
            float py=y==0?0:y==1?.27f:y==2?.73f:1;
            data.SetNextVertex(new Vertex{
                position=new Vector3(left+w*px,top+h*py,Vertex.nearZ),
                tint=new Color32(11,20,27,edge?(byte)0:(byte)(255*darkness))});
            if(x==0||y==0)continue;
            int i=(y-1)*4+(x-1);
            data.SetNextIndex((ushort)i);data.SetNextIndex((ushort)(i+1));data.SetNextIndex((ushort)(i+4));
            data.SetNextIndex((ushort)(i+4));data.SetNextIndex((ushort)(i+1));data.SetNextIndex((ushort)(i+5));
        }
    }

    internal static void Stroke(Painter2D p,float x,float y,float x2,float y2,Color color,float width=1.5f)
    {
        p.lineWidth=width;
        p.strokeColor=color;
        p.BeginPath();
        p.MoveTo(new Vector2(x,y));
        p.LineTo(new Vector2(x2,y2));
        p.Stroke();
    }
    internal static void Bar(Painter2D p,float x,float y,float w,float h,Color color)
    {
        if(w<=0 || h<=0)return;
        p.fillColor=color;
        p.BeginPath();
        p.MoveTo(new Vector2(x,y));
        p.LineTo(new Vector2(x+w,y));
        p.LineTo(new Vector2(x+w,y+h));
        p.LineTo(new Vector2(x,y+h));
        p.ClosePath();
        p.Fill();
    }
    internal static void Slat(Painter2D p,float x,float y,float w,float h,float slope,Color color)
    {
        if(w<=0 || h<=0)return;
        p.fillColor=color;
        p.BeginPath();
        p.MoveTo(new Vector2(x+slope,y));
        p.LineTo(new Vector2(x+w+slope,y));
        p.LineTo(new Vector2(x+w,y+h));
        p.LineTo(new Vector2(x,y+h));
        p.ClosePath();
        p.Fill();
    }

    internal static void BorderLine(Painter2D p,float x,float y,float x2,float y2,Color ink,float weight)
    {
        Stroke(p,x,y,x2,y2,Negative,weight+2.7f);
        Stroke(p,x,y,x2,y2,ink,weight);
    }

    internal static void Shape(Painter2D p,Vector2[] path,Vector2 anchor,float factor,Color body,Color edge,float width)
    {
        p.BeginPath();
        p.MoveTo(anchor+path[0]*factor);
        for(int i=1;i<path.Length;i++)p.LineTo(anchor+path[i]*factor);
        p.ClosePath();
        p.fillColor=body;
        p.Fill();
        p.strokeColor=edge;
        p.lineWidth=width;
        p.Stroke();
    }
    internal static void Plate(Painter2D p,float width,float height,Color color,float bevel=13f)
    {
        p.fillColor=color;
        p.BeginPath();
        p.MoveTo(Vector2.zero);
        p.LineTo(new Vector2(width,0));
        p.LineTo(new Vector2(width,height-bevel));
        p.LineTo(new Vector2(width-bevel,height));
        p.LineTo(new Vector2(0,height));
        p.ClosePath();
        p.Fill();
    }
    internal static void Diamond(Painter2D p,float x,float y,float r,Color color,float width)
    {
        p.BeginPath();
        p.MoveTo(new Vector2(x,y-r));
        p.LineTo(new Vector2(x+r,y));
        p.LineTo(new Vector2(x,y+r));
        p.LineTo(new Vector2(x-r,y));
        p.ClosePath();
        p.fillColor=Negative;
        p.Fill();
        p.strokeColor=color;
        p.lineWidth=width;
        p.Stroke();
    }
    internal static void Pulse(Painter2D p,float x,float y,float s,Color color)
    {
        Stroke(p,x-s,y,x-s*.56f,y,color,2.6f);
        Stroke(p,x-s*.56f,y,x-s*.28f,y-s*.51f,color,2.6f);
        Stroke(p,x-s*.28f,y-s*.51f,x+s*.08f,y+s*.53f,color,2.6f);
        Stroke(p,x+s*.08f,y+s*.53f,x+s*.37f,y-s*.25f,color,2.6f);
        Stroke(p,x+s*.37f,y-s*.25f,x+s*.51f,y,color,2.6f);
        Stroke(p,x+s*.51f,y,x+s,y,color,2.6f);
    }
    internal static void Arc(Painter2D p,float x,float y,float radius,float start,float length,Color color,float lineWidth)
    {
        if(length<=.01f) return;
        p.BeginPath();
        p.strokeColor=color;
        p.lineWidth=lineWidth;
        int steps = Mathf.Max(3,Mathf.CeilToInt(length*10));
        for(int i=0;i<=steps;i++)
        {
            float a=start+length*i/steps;
            Vector2 point=new Vector2(x+Mathf.Cos(a)*radius,y+Mathf.Sin(a)*radius);
            if (i==0) p.MoveTo(point);else p.LineTo(point);
        }
        p.Stroke();
    }
}

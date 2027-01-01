using UnityEngine;

/// <summary>Projects 48-unit world markers in panel space. Preserve bearing at the
/// edges and leave room for the scaled status instruments, including their labels.</summary>
public static class VisorProjection
{
    // A marker is an instruction to look, not a replacement sight. Preserve
    // its bearing at the edge of a small clear circle around the optical axis.
    internal static Vector2 ClearSight(Vector2 at,Vector2 center)
    {
        var delta=at-center;
        if(delta.sqrMagnitude>=69*69)return at;
        if(delta.sqrMagnitude<4f)return center+Vector2.down*69;
        return center+delta.normalized*69;
    }

    internal static bool CoversPrompt(Vector2 point,Vector2 center,bool focus,Vector2 caption,EquipmentLayout layout)
    {
        if(focus && Mathf.Abs(point.x-center.x)<207 && point.y>center.y+60 && point.y<center.y+173)return true;
        return point.y>caption.y-26 && point.y<caption.y+38*layout.CaptionScale+26 &&
            point.x>caption.x-26 && point.x<caption.x+374*layout.CaptionScale+26;
    }

    // Screen-space Y increases downward in UI Toolkit. Behind always lands on the lower arc.
    public static Vector2 WarningDirection(Vector3 local,Vector3 viewport)
    {
        if(local.z<=0)
        {
            var flat=new Vector2(local.x,-local.z);
            return flat.sqrMagnitude<.0001f?Vector2.up:flat.normalized;
        }
        var offset=new Vector2(viewport.x-.5f,.5f-viewport.y);
        return offset.sqrMagnitude<.0001f?Vector2.down:offset.normalized;
    }

    public static Vector2 WarningPosition(Vector2 axis,float width,float height,float scale,int layer)
    {
        Vector2 center=new Vector2(.5f*width,.5f*height);
        float xRadius=width*.448f;
        float yRadius=height*.311f;
        var mark=center+new Vector2(axis.x*xRadius,axis.y*yRadius);
        mark.y=Mathf.Clamp(mark.y,Mathf.Max(137,75+79*scale),height-Mathf.Max(191,53+116*scale));
        var grid=new EquipmentLayout(width,scale);
        if(grid.Stacked)
        {
            float left=grid.KitLeft-28;
            float top=height-grid.Bottom-EquipmentLayout.KitHeight*grid.KitScale-28;
            if(mark.x>left && mark.y>top)
            {
                // Intersect the same bearing with either free edge. Near the
                // corner, stack subsequent arrows along it, clear of the sight.
                var d=mark-center;
                float u=(left-center.x)/d.x;
                float v=(top-center.y)/d.y;
                mark=center+d*Mathf.Clamp01(Mathf.Max(u,v));
                if((mark-center).sqrMagnitude<245*245)
                {
                    float gap=Mathf.Clamp(layer,0,4)*38f;
                    return u>=v ? new Vector2(mark.x,Mathf.Min(height-180,mark.y+gap)) :
                        new Vector2(Mathf.Min(width-40,mark.x+gap),mark.y);
                }
            }
        }
        return Vector2.MoveTowards(mark,center,Mathf.Min(4,Mathf.Max(0,layer))*38);
    }

    // A circular rescue marker and a navigation diamond can share a bearing at
    // the viewport edge. Preserve that bearing and give the smaller optional cue
    // the next free position. The sight takes priority if there isn't room.
    internal static bool SeparateSignal(ref Vector2 at,Vector2 center,Vector2? objective,VisorWarnings warnings)
    {
        const float gap=59f;
        for(int step=0;step<4;step++)
        {
            if(warnings!=null && warnings.Offscreen>0)at=warnings.ClearObjective(at,center);
            if((at-center).sqrMagnitude<86*86)return false;
            if(!objective.HasValue || (objective.Value-at).sqrMagnitude>=gap*gap)return true;
            at=Vector2.MoveTowards(at,center,gap+2f);
        }
        return false;
    }

    public static Vector2 Place(Vector3 point,float width,float height,float scale,
        float elevation=0,bool closeTrack=false)
    {
        Vector2 center=new Vector2(width*.5f,height*.5f);
        Vector2 delta=new Vector2((point.x-.5f)*width,(.5f-point.y)*height);
        if(point.z<=0)
        {
            // Straight behind has no projected heading. Use the lower edge, never the sight.
            delta=delta.sqrMagnitude<.01f?Vector2.up:-delta.normalized;
            delta*=Mathf.Max(width,height)*2;
        }
        else delta.y-=elevation;
        float w=width*(closeTrack?.43f:.44f);
        float h=height*(closeTrack?.29f:.365f);
        float excess=Mathf.Max(1,Mathf.Max(Mathf.Abs(delta.x)/w,Mathf.Abs(delta.y)/h));
        var at=center+delta/excess;
        var kit=new EquipmentLayout(width,scale);
        if(at.x>kit.KitLeft-30 && at.x<width-kit.Right+30)
            at.y=Mathf.Min(at.y,height-kit.Bottom-EquipmentLayout.KitHeight*kit.KitScale-31);
        float left=70f+413f*scale;
        float right=width-70f-284f*scale;
        if(at.x<left) at.y=Mathf.Min(at.y,height-71f-74f*scale);
        if(at.x>right) at.y=Mathf.Min(at.y,height-71f-120f*scale);
        if(Mathf.Abs(at.x-center.x)<219f) at.y=Mathf.Min(at.y,height-220f);
        if(at.x<70f+550f*Mathf.Min(scale,1.18f))
            at.y=Mathf.Max(at.y,72f+86f*scale+39f*Mathf.Min(scale,1.18f));
        else at.y=Mathf.Max(at.y,130f);
        return at;
    }
}

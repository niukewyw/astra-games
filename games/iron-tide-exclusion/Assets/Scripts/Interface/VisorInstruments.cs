using UnityEngine;
using UnityEngine.UIElements;
using static HudInk;

public sealed partial class HUDController
{
    private float damageTail,tailFrom,tailAt,contactKick;
    private int taskState;
    private bool scaledWithLift,guardCooling;
    private int lastProjectorState;
    private float tipSpan;

    private void PaintScore(MeshGenerationContext ctx)
    {
        Shade(ctx,-79,-52,403,160,.66f,.23f,.21f);
        var p=ctx.painter2D;
        Slat(p,215,32,3,22,4,Orange);
        Slat(p,221,32,2,22,4,Edge);
    }

    private void PaintTip(MeshGenerationContext ctx)
    {
        float w=Mathf.Clamp(tipSpan,160,680);
        Shade(ctx,-73,-22,w+139,83,.76f,.13f,.16f);
        Bar(ctx.painter2D,0,8,3,17,Cyan);
    }

    private void FitTip(float width)
    {
        tipArea.style.width=width;
        tipBox.style.width=width-11;
        float size=VisorLogic.Fit(tipBox.text,width-11,17,12);
        tipBox.style.fontSize=size;
        // Measure only when the binding or hint changes, never in a paint callback.
        var measure=tipBox.MeasureTextSize(tipBox.text,0,VisualElement.MeasureMode.Undefined,
            0,VisualElement.MeasureMode.Undefined);
        tipSpan=measure.x>0?Mathf.Min(width,measure.x+22):width;
        tipArea.MarkDirtyRepaint();
    }

    private void UpdateHealth(float t)
    {
        int value=Mathf.CeilToInt(player.CurrentHealth);
        bool changed=value!=hp;
        if(changed)
        {
            float current=Mathf.Clamp01(player.CurrentHealth*.01f);
            bool lost=hp>=0 && value<hp && !GameSettings.Current.reducedMotion;
            tailFrom=lost?Mathf.Max(damageTail,healthRatio):current;
            tailAt=t;
            healthRatio=current;
            hp=value;
            health.text=hp.ToString();
            health.style.color=hp<=30?DangerInk:Ice;
        }
        float trail=GameSettings.Current.reducedMotion?healthRatio:
            Mathf.Lerp(tailFrom,healthRatio,Mathf.InverseLerp(.12f,.58f,t-tailAt));
        if(!changed && Mathf.Approximately(trail,damageTail))return;
        damageTail=trail;
        armor.MarkDirtyRepaint();
    }

    private static readonly Vector2[] ShieldPath={
        new(-10,-8),new(0,-11),new(10,-8),new(9,3),new(6,8),new(0,12),new(-6,8),new(-9,3)
    };
    private static readonly Vector2[] CellPath={
        new(-13,-9),new(-8,-14),new(8,-14),new(13,-9),new(13,10),new(8,15),new(-8,15),new(-13,10)
    };

    private static void ShieldGlyph(Painter2D p,float x,float y,float unit,Color color)
    {
        Shape(p,ShieldPath,new Vector2(x,y),unit,Ink,color,2.1f*unit);
        Stroke(p,x-6*unit,y+unit,x,y-3*unit,color,2f*unit);
        Stroke(p,x,y-3*unit,x+6*unit,y+unit,color,2f*unit);
        Stroke(p,x,y-2*unit,x,y+6*unit,color,2*unit);
    }

    private static void ProjectorGlyph(Painter2D p,float x,float y,Color tint,float life)
    {
        Stroke(p,x-10,y+9,x+10,y+9,tint,2.5f);
        Stroke(p,x-8,y+7,x-5,y+3,tint,2.4f);
        Stroke(p,x+8,y+7,x+5,y+3,tint,2.4f);
        Arc(p,x,y-3,7.75f,0,Mathf.PI*2,tint,2.1f);
        Arc(p,x,y-3,3.3f,0,Mathf.PI*2,life>0?Ice:tint,2);
        if(life>0)Arc(p,x,y-3,11,-Mathf.PI*.5f,Mathf.PI*2*life,Cyan,2.1f);
    }

    private static void PodGlyph(Painter2D p,float x,float y,PodMode pod,Color tint)
    {
        if(pod==PodMode.Rotor)
        {
            Arc(p,x,y,15,0,Mathf.PI*2,tint,2.2f);
            Arc(p,x,y,7,0,Mathf.PI*2,tint,2.4f);
            for(int i=0;i<3;i++)
            {
                float a=.1f+i*2.0944f;
                Arc(p,x,y,11.1f,a,1.32f,Cyan,2.4f);
                Stroke(p,x+Mathf.Cos(a)*15,y+Mathf.Sin(a)*15,x+Mathf.Cos(a+.32f)*19,
                    y+Mathf.Sin(a+.32f)*19,tint,2.7f);
            }
            return;
        }
        if(pod==PodMode.Decoy)
        {
            Bar(p,x-3,y-6,6,12,tint);
            for(int i=0;i<2;i++)
            for(int side=0;side<2;side++)
                Arc(p,x,y,10+i*6,side*Mathf.PI-.88f,1.76f,i==0?tint:Cyan,2.7f);
            Bar(p,x-7,y+13,14,2.4f,tint);
            return;
        }
        if(pod==PodMode.Arc)
        {
            Shape(p,CellPath,new Vector2(x,y),1,Ink,tint,2.4f);
            Stroke(p,x+4,y-10,x-6,y+1,Cyan,3f);
            Stroke(p,x-6,y,x+6,y,Cyan,3f);
            Stroke(p,x+6,y-1,x-4,y+10,Cyan,3f);
            return;
        }
        Arc(p,x-2,y+3,12.8f,0,Mathf.PI*2,tint,2.7f);
        Stroke(p,x-8,y-10,x-8,y-15,tint,2.5f);
        Stroke(p,x-9,y-15,x+9,y-15,tint,2.8f);
        Stroke(p,x+8,y-15,x+16,y-5,tint,2.7f);
        Stroke(p,x+16,y-6,x+16,y+3,tint,2.7f);
        Pulse(p,x-2,y+3,8.6f,Cyan);
    }

    private void PaintKit(MeshGenerationContext ctx)
    {
        var p=ctx.painter2D;
        Shade(ctx,-58,-55,420,225,.74f,.15f,.17f);
        if(!player || !player.Kit)return;
        var kit=player.Kit;
        var field=player.Projector;
        var guard=kit.Guard;
        float t=Time.time;
        var shield=guard.ReadyIn(t)>0?Muted:Cyan;
        ShieldGlyph(p,12,14,1,shield);
        if(field)
        {
            var arcInk=field.Active || field.ReadyIn<=0?Cyan:Muted;
            float life=field.ActiveSeconds/ArcProjector.Lifetime;
            ProjectorGlyph(p,155,15,arcInk,life);
        }
        Bar(p,2,34,128,1.4f,Edge);
        Bar(p,146,34,145,1.4f,Edge);
        if(kit.Guarding)ShieldGlyph(p,23,62,1.45f,Cyan);
        else PodGlyph(p,23,62,kit.Selected,kit.Count==0?Muted:Ice);

        int cells=kit.Guarding?T6Guard.Capacity:kit.Capacity;
        int full=kit.Guarding?guard.Bars:kit.Count;
        float step=42f/Mathf.Max(1,cells);
        float recovery=kit.Selected==PodMode.Rotor && kit.RotorRecovery>0?
            VisorLogic.Meter(kit.RotorRecovery,TacticalKit.RotorCooldown):0;
        for(int i=0;i<cells;i++)
        {
            float x=2+i*step,w=step-2;
            Slat(p,x,90,w,5,2,Edge);
            float amount=i<full?1:kit.Guarding?0:recovery;
            Slat(p,x,90,w*amount,5,2,kit.Guarding || recovery>0?Cyan:Orange);
        }
        if(!kit.Guarding && kit.RotorFlying && kit.Selected==PodMode.Rotor)
        {
            float s=kit.RotorReturning?-1:1;
            BorderLine(p,23+8*s,92,23-4*s,86,Cyan,2);
            BorderLine(p,23+8*s,92,23-4*s,98,Cyan,2);
        }
    }

    private void PaintContact(Painter2D p)
    {
        float inner=(markedKill?13.3f:12f)+contactKick*3;
        float outer=inner+(markedKill?10.5f:8.6f);
        for(int i=0;i<4;i++)
        {
            float a=(i+.5f)*Mathf.PI*.5f,x=Mathf.Cos(a),y=Mathf.Sin(a);
            BorderLine(p,67+x*inner,67+y*inner,67+x*outer,67+y*outer,
                markedKill?Orange:Ice,markedKill?3.6f:2.8f);
            if(markedKill)
            {
                float l=outer+5;
                BorderLine(p,67+x*l-3*y,67+y*l+3*x,67+x*l+3*y,67+y*l-3*x,Ice,2.3f);
            }
            else Stroke(p,67+x*(outer-3),67+y*(outer-3),67+x*outer,67+y*outer,Cyan,2.9f);
        }
    }

    private void PaintSight(Painter2D p)
    {
        bool scatter=!maulSelected && slot==1;
        for(int i=0;i<4;i++)
        {
            float a=i*Mathf.PI*.5f,x=Mathf.Cos(a),y=Mathf.Sin(a);
            float end=aimGap+(i==3?6f:8.5f);
            if(scatter)
            {
                Arc(p,67,67,aimGap+3f,a-.34f,.68f,Negative,5.2f);
                Arc(p,67,67,aimGap+3f,a-.34f,.68f,Ice,2.4f);
            }
            else BorderLine(p,67+x*aimGap,67+y*aimGap,67+x*end,67+y*end,Ice,2.3f);
        }
        Bar(p,64.35f,64.35f,5.3f,5.3f,Negative);
        Bar(p,65.55f,65.55f,2.9f,2.9f,Cyan);
    }
}

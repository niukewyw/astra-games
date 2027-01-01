using UnityEngine;
using UnityEngine.UIElements;
using static HudInk;

// All bounds below use the visor's height-matched panel units. Keep the
// selected scale on narrow screens by moving equipment above ammunition.
internal readonly struct EquipmentLayout
{
    internal const float KitWidth=298f,KitHeight=114f;
    internal readonly float Right,Bottom,KitScale,KitLeft,Scale;
    internal readonly float CaptionOffset,CaptionLeft,CaptionScale,TipBottom,TipWidth,TipScale;
    internal readonly bool Stacked, Crowded;
    internal EquipmentLayout(float width,float scale)
    {
        Scale=Mathf.Clamp(scale,.75f,1.5f);
        Scale=Mathf.Min(Scale,Mathf.Max(.55f,(width-112f)/697f));
        KitScale=Mathf.Min(1.2f,Scale);
        float left=40f+413f*Scale;
        float grip=46f+308f*Scale;
        Stacked=width<left+grip+KitWidth*KitScale+20f;
        // Even a square window keeps one warning lane alongside the raised
        // equipment strip. Standard 4:3 and wider screens keep the chosen size.
        if(Stacked)KitScale=Mathf.Min(KitScale,Mathf.Max(.75f,(width*.5f-234)/KitWidth));
        Right=Stacked?46f:grip;
        Bottom=Stacked?38f+132f*Scale:38f;
        KitLeft=width-Right-KitWidth*KitScale;
        CaptionScale=Mathf.Clamp(Scale,.92f,1.1f);
        float caption=374*CaptionScale;
        float center=(width-caption)*.5f;
        // A wide kit over the magazine must never push captions up to the
        // reticle. Shift the subtitle a few units left on a 4:3 display.
        CaptionLeft=Stacked?Mathf.Max(16,Mathf.Min(center,KitLeft-caption-14)):center;
        float pad=38f*CaptionScale+12;
        float overhead=99f;
        if(CaptionLeft<left+12)overhead=Mathf.Max(overhead,38+74*Scale+pad);
        if(CaptionLeft+caption>width-58f-284*Scale)overhead=Mathf.Max(overhead,36+119*Scale+pad);
        if(!Stacked && CaptionLeft+caption>KitLeft-12)overhead=Mathf.Max(overhead,Bottom+KitHeight*KitScale+pad);
        Crowded=overhead>99f || Stacked;
        CaptionOffset=overhead;
        TipScale=Mathf.Clamp(Scale,.92f,1.1f);
        TipBottom=52f+74f*Scale;
        TipWidth=Mathf.Min(660f,Mathf.Max(230f,KitLeft-66f)/TipScale);
    }
}

public sealed partial class HUDController
{
    private VisorNotification notifications;
    private VisorProtection protection;

    internal void ReportDefeat(EnemyType type,bool elite)
    {
        refreshAt=-1f;
        if (message==null || !notifications.TryDefeat(Time.time,!string.IsNullOrEmpty(focus))) return;
        string title=elite?"重装队长":mission?mission.KillLabel:type==EnemyType.Scout?"巡察机":"重装守卫";
        message.text=title+"已失效";
    }
}

// There is one notice slot. A missed defeat notification is discarded immediately.
// The reticle's kill mark remains independent and has no effect on this timer.
internal struct VisorNotification
{
    internal float Expires { get; private set; }
    private bool defeat;

    internal void Publish(float now,float duration)
    {
        defeat=false;
        Expires=now+duration;
    }

    internal bool TryDefeat(float now,bool interacting)
    {
        if (interacting || now<Expires) return false;
        defeat=true;
        Expires=now+1.2f;
        return true;
    }

    internal bool ReservesHint(float now) => !defeat && now<Expires;

    internal bool Visible(float now,bool occupied)
    {
        if (defeat && occupied)
        {
            defeat=false;
            Expires=now;
        }
        return now<Expires;
    }
}

// The open space above the right end of the health bar stays clear of both
// the health number and pulse binding. Scaling is inherited from the parent.
internal sealed class VisorProtection
{
    private const int Width=68;
    private readonly VisualElement indicator;
    private float window;
    internal int Fill { get; private set; }

    internal VisorProtection(VisualElement health)
    {
        indicator=Area(health,144,7,Width,36,"deployment-protection");
        indicator.generateVisualContent+=Paint;
        Text(indicator,16,0,52,28,"保护中",16,Cyan,TextAnchor.MiddleRight,true);
        Show(indicator,false);
    }

    internal void Refresh(float seconds,bool reduced)
    {
        if (!(seconds>0f) || !float.IsFinite(seconds))
        {
            if (window>0f) Show(indicator,false);
            window=0f;
            Fill=0;
            return;
        }
        if (window==0f) Show(indicator,true);
        window=Mathf.Max(window,seconds);
        // Use actual remaining protection, including a restored checkpoint.
        // Reduced motion keeps a steady label and a four-step countdown.
        float ratio=seconds/window;
        if (reduced) ratio=Mathf.Ceil(ratio*4f)*.25f;
        int fill=Mathf.Clamp(Mathf.CeilToInt(Width*ratio),1,Width);
        if (fill!=Fill)
        {
            Fill=fill;
            indicator.MarkDirtyRepaint();
        }
        indicator.style.opacity=reduced ? 1f : Mathf.Lerp(.5f,1f,seconds/.25f);
    }

    private void Paint(MeshGenerationContext context)
    {
        Shade(context,-19,-12,106,58,.64f,.15f,.15f);
        var p=context.painter2D;
        // Shield with an open centre, readable independently of its tint.
        Stroke(p,1,8,8,6,Cyan,2);
        Stroke(p,8,6,15,8,Cyan,2);
        Stroke(p,15,8,14,17,Cyan,2);
        Stroke(p,14,17,8,22,Cyan,2);
        Stroke(p,8,22,2,17,Cyan,2);
        Stroke(p,2,17,1,8,Cyan,2);
        Bar(p,0,30,Width,3,Negative);
        Bar(p,0,30,Fill,2,Cyan);
    }
}

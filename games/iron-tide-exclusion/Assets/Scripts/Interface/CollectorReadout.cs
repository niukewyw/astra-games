using UnityEngine;
using UnityEngine.UIElements;
using static HudInk;

// A short sight-line cue. The world ring stays legible when teaching text is off.
public sealed partial class HUDController
{
    private VisualElement collectorPanel;
    private Label collectorLabel;
    private int collectorMark=-1, collectorValue;
    private float collectorFill;
    private Color collectorTint;
    private void BuildCollectorReadout()
    {
        collectorPanel=Area(root,0,0,214,41,"collector");
        collectorPanel.generateVisualContent+=PaintCollector;
        collectorLabel=Text(collectorPanel,7,1,200,30,"",17,Ice,TextAnchor.MiddleCenter,true);
        Show(collectorPanel,false);
    }
    private void PaintCollector(MeshGenerationContext context)
    {
        var p=context.painter2D;
        Shade(context,-39,-16,292,76,.91f);
        Bar(p,15,32,184,3,Edge);
        if(collectorFill>0f)Bar(p,15,32,184*collectorFill,4,collectorTint);
        if(collectorMark==2)
        {
            Stroke(p,7,16,13,22,Cyan,2.5f);
            Stroke(p,13,22,22,11,Cyan,2.5f);
        }
    }
    private void UpdateCollectorReadout(float cx,float cy,bool priority)
    {
        var field=StratusCatalyst.Instance;
        bool exposed=field && !priority && (field.LastPulseAge<1.42f || field.LastShotAge<.68f ||
            OnCollector(field));
        Show(collectorPanel,exposed);
        if(!exposed){collectorMark=-1;return;}
        Move(collectorPanel,cx-107,cy+78);
        int mark=field.LastPulseAge<1.42f?4:field.ReadyIn>0?3:field.Armed?2:field.Fraction>0?1:0;
        int value=mark==4?field.LastLinks:mark==3?Mathf.CeilToInt(field.ReadyIn*10):Mathf.FloorToInt(field.Fraction*100f);
        if(mark==collectorMark && value==collectorValue)return;
        collectorMark=mark;
        collectorValue=value;
        collectorTint=mark==3?Orange:Cyan;
        collectorFill=mark==4?1:mark==3?1f-field.ReadyIn/StratusCatalyst.Cooldown:field.Fraction;
        collectorLabel.text=mark switch
        {
            4=>$"阵列放电   ·   命中 {value}",
            3=>$"球芯冷却    {value/10f:0.0} 秒",
            2=>"满能   ·   等待敌人进入",
            1=>$"球芯充能    {value}%",
            _=>GameSettings.Current.hideHints?"球芯    0%":"射击球芯   ·   充能"
        };
        collectorPanel.MarkDirtyRepaint();
    }
    private bool OnCollector(StratusCatalyst field)
    {
        const float span=64f;
        Ray ray=OperatorCamera.SightRay(player,span);
        var offset=field.transform.position-ray.origin;
        if(Vector3.Dot(ray.direction,offset)<=0f ||
           Vector3.Cross(ray.direction,offset).sqrMagnitude>1f)return false;
        return ShotTrace.Cast(ray,span,out var contact) && contact.collider.gameObject==field.gameObject;
    }
#if TIDE_QA
    internal string CollectorForProbe=>collectorPanel!=null && collectorPanel.style.display.value!=DisplayStyle.None
        ?collectorLabel.text:"";
#endif
}

using UnityEngine;
using UnityEngine.Rendering;

/// <summary>Short three-dimensional discharge along an already tested hit segment.
/// Main spine and two split paths share the same impact and fade in game time.</summary>
internal sealed class StratusArc : MonoBehaviour
{
    private LineRenderer spine,front,back;
    private float started;
    private bool reduced;
    private const float Duration=.34f;

    internal static void Strike(StratusDeck owner,Vector3 start,Vector3 end,int variant)
    {
        if(SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null)return;
        var burst=new GameObject("Discharge").AddComponent<StratusArc>();
        burst.transform.SetParent(owner.transform,false);
        burst.reduced=GameSettings.Current.reducedMotion;
        burst.started=Time.time;
        var axis=(end-start).normalized;
        var tangent=Vector3.Cross(axis,Mathf.Abs(axis.y)>.91f?Vector3.forward:Vector3.up).normalized;
        var upright=Vector3.Cross(tangent,axis);
        var random=new System.Random(10133+variant*383);
        float R()=>(float)(random.NextDouble()*2-1);
        int count=Mathf.Clamp(Mathf.RoundToInt(Vector3.Distance(start,end)*2.1f),11,39);
        Vector3[] steps=new Vector3[count];
        float span=Mathf.Min(.136f,(end-start).magnitude*.017f);
        for(int i=0;i<count;i++)
        {
            float t=i/(count-1f);
            float gain=span*Mathf.Sin(t*Mathf.PI);
            var drift=tangent*(R()+Mathf.Sin(t*15f+variant)) + upright*(R()*.902f+Mathf.Cos(t*22.1f));
            steps[i]=Vector3.Lerp(start,end,t)+gain*drift;
        }
        steps[0]=start; steps[count-1]=end;
        LineRenderer Path(string label,Vector3[] points,float a,float b)
        {
            var line=TacticalSignals.Strand(burst.transform,label,points.Length);
            line.sharedMaterial=owner.Discharge;
            line.startWidth=a; line.endWidth=b;
            line.numCornerVertices=2;
            line.numCapVertices=1;
            line.SetPositions(points);
            return line;
        }
        LineRenderer Branch(int cut,int last,float sign)
        {
            var pts=new Vector3[last-cut+1];
            for(int i=0;i<pts.Length;i++)
            {
                float q=i/(pts.Length-1f);
                var side=tangent*(sign*(1.84f+.62f*R()))+upright*(1.13f*R());
                pts[i]=steps[cut+i]+span*Mathf.Sin(q*Mathf.PI)*side;
            }
            return Path("Return filament",pts,.126f,.052f);
        }
        burst.spine=Path("Current",steps,.279f,.185f);
        burst.front=Branch(1,count/2,1);
        burst.back=Branch(count/2-1,count-1,-1);
        burst.Fade(0f);
    }

    private void Fade(float t)
    {
        var main=Color.white;
        main.a=(reduced?.86f:1f)*(1f-Mathf.SmoothStep(0,1,Mathf.Clamp01((t-.28f)/.72f)));
        spine.startColor=spine.endColor=main;
        var accent=new Color(.55f,.977f,1f,main.a*(1f-t)*.94f);
        front.startColor=front.endColor=accent;
        back.startColor=back.endColor=accent;
    }
    private void Update()
    {
        float t=(Time.time-started)/Duration;
        if(t>=1f){Destroy(gameObject);return;}
        if(Time.deltaTime>0f)Fade(t);
    }
}

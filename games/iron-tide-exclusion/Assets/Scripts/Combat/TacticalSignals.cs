using UnityEngine;
using UnityEngine.Rendering;

// Reuse the mixer's pooled voices, distance rolloff, wall filtering, pause and
// effects slider. These are short mechanical cues, not dialogue or music.
public sealed partial class AudioFeedback
{
    internal void KitSwitch(Vector3 at) => One(handling[0],at,.19f,1.33f,0f,88);
    internal void KitDraw(Vector3 at,bool blade) => One(handling[blade?1:0],at,.29f,blade?1.32f:.84f,0f,72);
    internal void KitSweep(Vector3 at) => One(handling[2],at,.27f,1.58f,0f,68);
    internal void KitCast(Vector3 at) => One(handling[2],at,.28f,.86f,.27f,76);
    private AudioClip fanL5,leftL5,rightL5,arcA4,relayA4;
#if UNITY_EDITOR || TIDE_QA
    internal bool BeaconVoices=>fanL5 && leftL5 && rightL5 && arcA4 && relayA4;
#endif
    internal void KitEmit(Vector3 at,PodMode mode,int sequence=0)
    {
        switch(mode)
        {
            case PodMode.Pulse:
                One(heavy,at,.93f,.68f,.94f,38);
                One(tone,at,.54f,.48f,1f,73);
                alertUntil=Time.time+2.2f;
                break;
            case PodMode.Arc:
                if(sequence==0)
                {
                    // K4 has a separate mechanical and electrical signature.
                    One(tone,at,.41f,1.31f,1f,82);
                    One(metal[1],at,.23f,1.49f,1f,135);
                }
                else
                {
                    var snap=(sequence&1)==1 ? arcA4??=Load("A4Arc") : relayA4??=Load("A4Relay");
                    One(snap,at,.452f,sequence>2?.96f:1f,1f,81);
                }
                break;
            case PodMode.Decoy:
                if(sequence==1)One(fanL5??=Load("L5Latch"),at,.365f,1,1,110);
                var foot=(sequence&1)==1 ? leftL5??=Load("L5Port") : rightL5??=Load("L5Starboard");
                One(foot,at,.54f,sequence==3?1.051f:sequence==4?.957f:1f,1,87);
                break;
        }
    }
}

internal static class TacticalSignals
{
    private static readonly int Emission=Shader.PropertyToID("_EmissionColor");
    private sealed class RestPose
    {
        internal readonly Quaternion Rotation;
        internal RestPose(Transform node) => Rotation=node.localRotation;
    }
    // The same prop can be cycled repeatedly. Keep the imported FBX bind
    // rotation without holding destroyed pods in a global dictionary.
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Transform,RestPose> CarryRest=new();
    private static bool Graphics => SystemInfo.graphicsDeviceType!=GraphicsDeviceType.Null;
    internal static Color Tint(PodMode mode) => mode switch
    {
        PodMode.Arc=>new Color(.12f,.76f,1f),
        PodMode.Decoy=>new Color(.48f,1f,.29f),
        _=>new Color(1f,.32f,.05f)
    };

    internal static void Style(Transform root,PodMode mode)
    {
        if(!root)return;
        foreach(var node in root.GetComponentsInChildren<Transform>(true))
        {
            if(node.name=="PulseCarry" && node.parent)
            {
                var rest=CarryRest.GetValue(node,t=>new RestPose(t));
                var axis=node.parent.InverseTransformDirection(root.right);
                float angle=mode==PodMode.Pulse?0:mode==PodMode.Arc?42:86;
                node.localRotation=Quaternion.AngleAxis(angle,axis)*rest.Rotation;
            }
            if(node.name!="Signal_PulsePod" || !node.TryGetComponent<Renderer>(out var signal))continue;
            var values=new MaterialPropertyBlock();
            signal.GetPropertyBlock(values);
            values.SetColor(Emission,Tint(mode)*3.25f);
            signal.SetPropertyBlock(values);
        }
    }

    internal static string Model(PodMode mode)=>
        mode==PodMode.Pulse?"FoundryPulsePod":BeaconRig.Model(mode);

    internal static BeaconRig Prepare(Transform root,PodMode mode)
    {
        if(BeaconRig.Supported(mode))return new BeaconRig(root,mode);
        Style(root,mode);
        return null;
    }

    internal static GameObject Spawn(Transform parent,PodMode mode,out BeaconRig beacon)
    {
        beacon=null;
        if(!Graphics)return null;
        var template=Resources.Load<GameObject>("Station/"+Model(mode));
        if(!template)return null;
        var model=Object.Instantiate(template,parent,false);
        beacon=Prepare(model.transform,mode);
        return model;
    }

    internal static void Contact(Vector3 point,Vector3 normal,bool metal,int count)
    {
        CombatEffects.Instance?.Impact(point,normal,metal,count);
        AudioFeedback.Instance?.PlayImpact(point,metal);
    }

    internal static void Mark(RaycastHit hit,Vector3 direction,bool heavy,int seed)
    {
        var fx=CombatEffects.Instance;
        if(!fx || !fx.TryGetComponent<ImpactScars>(out var marks))return;
        // A short final sweep measures travel within one substep. Recheck
        // the actual contact rather than stamping the previous bounce.
        if(heavy)
        {
            var host=hit.collider;
            if(!Physics.Raycast(hit.point+hit.normal*.23f,direction,out hit,.28f,
                PlayerController.QueryMask,QueryTriggerInteraction.Ignore) || hit.collider!=host)return;
        }
        marks.Record(hit,direction,heavy,seed);
    }

    internal static LineRenderer Strand(Transform parent,string name,int points)
    {
        var line=new GameObject(name).AddComponent<LineRenderer>();
        line.transform.SetParent(parent,false);
        line.sharedMaterial=Resources.Load<Material>("RuntimeSprites");
        line.receiveShadows=false;
        line.shadowCastingMode=ShadowCastingMode.Off;
        line.useWorldSpace=true;
        line.positionCount=points;
        return line;
    }

    internal static void Arc(Vector3 from,Vector3 to)
    {
        if(!Graphics)return;
        var line=Strand(null,"Field discharge",7);
        var normal=Vector3.Cross(to-from,Vector3.up).normalized;
        for(int i=0;i<=6;i++)
        {
            Vector3 p=Vector3.Lerp(from,to,i/6f);
            if(i>0 && i<6)p+=normal*((i%2==0?-.054f:.072f)*Mathf.Sin(i*.53f));
            line.SetPosition(i,p);
        }
        line.startWidth=.039f;
        line.endWidth=.018f;
        line.startColor=Tint(PodMode.Arc);
        line.endColor=Color.white;
        Object.Destroy(line.gameObject,GameSettings.Current.reducedMotion?.26f:.18f);
    }

    internal sealed class Wave
    {
        private const int Segments=40;
        private readonly LineRenderer line;
        private readonly Color color;
        private readonly Vector3 source;
        private readonly Vector3[] reach=new Vector3[Segments];
        internal static Wave Create(Transform root,Vector3 normal,PodMode mode) =>
            Graphics ? new Wave(root,normal,mode) : null;

        private Wave(Transform root,Vector3 normal,PodMode mode)
        {
            source=root.position;
            color=Tint(mode);
            line=Strand(root,"Field edge",Segments);
            line.loop=true;
            float radius=mode==PodMode.Pulse ? TacticalKit.PulseRadius :
                mode==PodMode.Arc ? TacticalKit.ArcRadius : 1.48f;
            var orient=Quaternion.FromToRotation(Vector3.up,normal);
            for(int i=0;i<Segments;i++)
            {
                float angle=2f*Mathf.PI*i/Segments;
                Vector3 direction=orient*new Vector3(Mathf.Cos(angle),0,Mathf.Sin(angle));
                float size=Physics.Raycast(source,direction,out var barrier,radius,
                    RuntimeNavMeshBuilder.GeometryMask,QueryTriggerInteraction.Ignore) ?
                    Mathf.Max(.02f,barrier.distance-.02f):radius;
                reach[i]=direction*size;
            }
        }

        internal void Refresh(float age)
        {
            float t=Mathf.Clamp01(age/.45f);
            line.enabled=t<1f;
            if(!line.enabled)return;
            float scale=GameSettings.Current.reducedMotion?1f:1f-Mathf.Pow(1f-t,3f);
            for(int i=0;i<Segments;i++)line.SetPosition(i,source+reach[i]*scale);
            line.startWidth=line.endWidth=Mathf.Lerp(.064f,.023f,t);
            Color tint=color;
            tint.a=.88f*(1f-t);
            line.startColor=line.endColor=tint;
        }
    }
}

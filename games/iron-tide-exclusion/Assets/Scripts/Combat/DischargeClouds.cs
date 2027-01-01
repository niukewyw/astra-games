using UnityEngine;
using UnityEngine.Rendering;

// Only the ignition follows the animated weapon. Residue and spall are emitted once into
// world space. All surfaces have a circular support and a zero-density rim.
[DefaultExecutionOrder(240)]
internal sealed class DischargeClouds : MonoBehaviour
{
    private struct Packet
    {
        public Transform nozzle;
        public PrismRig owner;
        public Vector3 position, drift;
        public Color tint;
        public float fired, duration, radius, opacity, spin;
        public bool attached;
        public float travelStart;
    }

    private static readonly int Phase=Shader.PropertyToID("_Phase");
    private static readonly int Plasma=Shader.PropertyToID("_Plasma");
    private readonly Packet[] puffs=new Packet[48];
    private Camera world, optics;
    private Mesh shell;
    private Material vapour;
    private MaterialPropertyBlock state;
    private int cursor;

    public static DischargeClouds Install(CombatEffects effects,Camera view,Camera hands)
    {
        if(SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null)return null;
        var shader=Resources.Load<Shader>("Presentation/Outgas");
        if(!shader || !shader.isSupported)return null;
        var clouds=effects.gameObject.AddComponent<DischargeClouds>();
        clouds.world=view;
        view.depthTextureMode|=DepthTextureMode.Depth;
        clouds.optics=hands;
        clouds.shell=CreateShell();
        clouds.vapour=new Material(shader){name="Cooling propellant",hideFlags=HideFlags.DontSave};
        clouds.state=new MaterialPropertyBlock();
        return clouds;
    }

    private ref Packet Emit()
    {
        cursor=(cursor+1)%puffs.Length;
        ref var p=ref puffs[cursor];
        p=default;
        p.fired=Time.time;
        p.spin=(cursor*37+Time.frameCount*13)%233*.113f;
        return ref p;
    }

    public void Fire(PrismRig rig,Transform nozzle,Color tint,bool heavy)
    {
        ref var p=ref Emit();
        p.nozzle=nozzle;
        p.owner=rig;
        p.attached=true;
        p.travelStart=.039f;
        p.tint=tint;
        p.duration=heavy?.422f:.324f;
        p.radius=heavy?.102f:.086f;
        p.opacity=(heavy?.55f:.51f)*Mathf.Lerp(1,.32f,rig.AimAmount);
    }

    public void Contact(Vector3 position,Vector3 normal,bool armour)
    {
        ref var p=ref Emit();
        p.position=position+normal*.024f;
        p.drift=normal*(armour?.86f:.46f)+Vector3.up*.30f;
        p.radius=armour?.187f:.127f;
        p.opacity=armour?.78f:.62f;
        p.duration=armour?.357f:.293f;
        p.tint=armour?new Color(1,.37f,.108f):new Color(1,.623f,.26f);
    }

    private void LateUpdate()
    {
        var display=OperatorCamera.Display(world);
        if(!display || !optics || !display.enabled)return;
        bool external=display!=world;
        float now=Time.time;
        var viewer=display.transform;
        Vector3 eye=viewer.position,forward=viewer.forward;
        bool economy=QualitySettings.GetQualityLevel()<=1;
        bool calm=GameSettings.Current.reducedMotion;
        var render=new RenderParams(vapour){
            shadowCastingMode=ShadowCastingMode.Off,receiveShadows=false,lightProbeUsage=LightProbeUsage.Off,
            camera=display,matProps=state};
        for(int i=0;i<puffs.Length;i++)
        {
            ref var p=ref puffs[i];
            if(p.duration<=0)continue;
            float age=now-p.fired;
            float t=age/p.duration;
            if(t>=1 || (age>.057f && economy)){p=default;continue;}
            float heat=Mathf.Clamp01(1-age/(p.travelStart>0?.054f:.045f));
            bool muzzle=p.attached;
            if(muzzle)
            {
                if(!p.nozzle || !p.nozzle.gameObject.activeInHierarchy || !p.owner){p=default;continue;}
                // Use the actual, post-recoil point on the final optics frame to release the smoke.
                var bore=OperatorCamera.Socket(p.owner.transform).forward;
                Vector3 source=OperatorCamera.Socket(p.nozzle).position+bore*.042f;
                if(external)p.position=source;
                else
                {
                    var pixel=optics.WorldToScreenPoint(source);
                    if(pixel.z<=optics.nearClipPlane){p=default;continue;}
                    p.position=world.ScreenToWorldPoint(pixel);
                }
                p.drift=bore*.65f+viewer.right*(Mathf.Sin(p.spin)*.28f-.07f)+Vector3.up*.44f;
                if(age>=.039f)
                {
                    p.attached=muzzle=false;
                    p.nozzle=null;
                    p.owner=null;
                }
            }
            Vector3 centre=p.position;
            float elapsed=Mathf.Max(0,age-p.travelStart);
            if(muzzle)centre=OperatorCamera.Socket(p.nozzle).position+
                OperatorCamera.Socket(p.owner.transform).forward*(.034f+1.61f*age);
            else centre+=p.drift*(elapsed*(1.0f-.39f*t))+Vector3.up*(.036f*t*t);
            if(p.travelStart==0 && age<.14f)
                centre+=(eye-centre).normalized*(.021f*(1-age/.14f));
            Vector3 delta=centre-eye;
            float z=Vector3.Dot(delta,forward);
            if(z<=.165f || delta.sqrMagnitude>53*53)continue;
            float attenuation=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.165f,.58f,z));
            float strength=attenuation*(calm?.56f:1f);
            float opacity=p.opacity*(1-t)*(1-t)*strength;
            float flash=(p.travelStart>0 ? 1.15f : .96f)*heat*strength;
            if(muzzle)flash*=Mathf.Lerp(1,.48f,p.owner.AimAmount);
            if(opacity+flash<.006f)continue;
            float spread=p.radius*(.89f+1.13f*Mathf.Sqrt(t)+.19f*t);
            state.SetVector(Phase,new Vector4(t,flash,opacity,p.spin));
            var tint=p.tint;
            tint.a=muzzle?0:1;
            state.SetColor(Plasma,tint);
            render.camera=muzzle && !external?optics:display;
            render.layer=muzzle && !external?PrismRig.Layer:0;
            var rotation=viewer.rotation*Quaternion.AngleAxis(p.spin*71+t*38,Vector3.forward);
            var pose=Matrix4x4.TRS(centre,rotation,new Vector3(spread,spread*(1+.33f*t),1));
            Graphics.RenderMesh(render,shell,0,pose);
        }
    }

    private static Mesh CreateShell()
    {
        const int Count=16;
        var v=new Vector3[Count+1];
        var tri=new int[Count*3];
        for(int i=0;i<Count;i++)
        {
            float a=i*Mathf.PI*2/Count;
            v[i]=new Vector3(Mathf.Cos(a),Mathf.Sin(a),0);
            tri[i*3]=Count;
            tri[i*3+1]=i;
            tri[i*3+2]=(i+1)%Count;
        }
        var m=new Mesh{name="Gas field",hideFlags=HideFlags.DontSave,vertices=v,triangles=tri};
        m.RecalculateBounds();
        m.UploadMeshData(true);
        return m;
    }
    private void OnDestroy()
    {
        if(Application.isPlaying)
        {
            if(shell)Destroy(shell);
            if(vapour)Destroy(vapour);
        }
        else
        {
            if(shell)DestroyImmediate(shell);
            if(vapour)DestroyImmediate(vapour);
        }
    }
}

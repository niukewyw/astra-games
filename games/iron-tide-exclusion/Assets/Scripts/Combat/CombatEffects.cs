using UnityEngine;
using UnityEngine.Rendering;

// Render the shot and debris without creating GameObjects, materials or colliders on the fire path.
// PrismRig updates its view transform and lens in LateUpdate at default order.
[ExecuteAlways,DefaultExecutionOrder(220)]
public sealed class CombatEffects : MonoBehaviour
{
    private enum Effect : byte { Line, Fragment, Flash, Trace }
    private struct Streak
    {
        public LineRenderer line;
        public Vector3 origin, velocity;
        public float started, duration;
        public Color tint;
        public Effect kind;
        public Transform socket, axis;
    }
    private readonly Streak[] pool = new Streak[96];
    private int cursor;
    private Material stroke, emission;
    private DischargeClouds residue;
    private Camera world, optics;
    private Light lamp;
    private float flashUntil;
    private Transform lightSocket;
    private readonly Vector3[] circle = new Vector3[96];
    private LineRenderer ring;
    private Vector3 center;
    private float scanAt = -100f;
    private static CombatEffects live;
    // Unity can destroy a native object while its managed wrapper remains.
    // The ?. operator checks the wrapper only. Publish an actual null for a
    // torn-down pool, including after an inactive EditMode fixture is removed.
    public static CombatEffects Instance
    {
        get
        {
            if(!live) { live=null; return null; }
            return live.isActiveAndEnabled && live.ring && live.lamp ? live : null;
        }
    }
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ClearRegistration() => live=null;

    public void Prepare(Camera player,Camera hands)
    {
        world = player;
        optics = hands;
        var shader=Resources.Load<Shader>("Presentation/Discharge");
        if(SystemInfo.graphicsDeviceType!=GraphicsDeviceType.Null && shader && shader.isSupported)
            emission=new Material(shader){name="Hot filaments",hideFlags=HideFlags.DontSave};
        stroke=emission ? emission : Resources.Load<Material>("RuntimeSprites");
        residue=DischargeClouds.Install(this,world,optics);
        for (int j=0; j<pool.Length; j++) pool[j].line = Line("Transient",2);
        ring = Line("Pulse wavefront",circle.Length);
        ring.loop = true;
        ring.useWorldSpace = false;
        for (int j=0;j<circle.Length;++j)
        {
            float theta = j*Mathf.PI*2f/circle.Length;
            circle[j] = new Vector3(Mathf.Cos(theta),0,Mathf.Sin(theta));
        }
        ring.SetPositions(circle);
        lamp = new GameObject("Discharge light").AddComponent<Light>();
        lamp.transform.SetParent(transform,false);
        lamp.type = LightType.Point;
        lamp.range = 2.8f;
        lamp.intensity = 2.9f;
        lamp.shadows = LightShadows.None;
        lamp.enabled = false;
        live=this;
    }
    private void OnDestroy()
    {
        if (ReferenceEquals(live,this)) live=null;
        if (emission)
        {
            if(Application.isPlaying)Destroy(emission);
            else DestroyImmediate(emission);
        }
    }
    private LineRenderer Line(string name,int points)
    {
        var line = new GameObject(name).AddComponent<LineRenderer>();
        line.transform.SetParent(transform,false);
        line.positionCount = points;
        line.textureMode=LineTextureMode.Stretch;
        line.sharedMaterial = stroke;
        line.shadowCastingMode = ShadowCastingMode.Off;
        line.receiveShadows = false;
        line.useWorldSpace = true;
        line.enabled = false;
        return line;
    }

    private ref Streak Begin(Effect kind,Color tint,float width,float lifetime,int layer=0)
    {
        // The first-person starburst shares this pool with impacts. A simultaneous
        // explosion must not steal its live slots before a single frame renders.
        float now=Time.time;
        for (int i=0;i<pool.Length;i++)
        {
            cursor=(cursor+1)%pool.Length;
            ref Streak previous=ref pool[cursor];
            if ((previous.kind!=Effect.Flash && previous.kind!=Effect.Trace) ||
                previous.duration<=0 || now-previous.started>=previous.duration) break;
        }
        ref Streak item=ref pool[cursor];
        item.kind=kind;
        item.socket=item.axis=null;
        item.started=now;
        item.duration=lifetime;
        item.tint=tint;
        var line=item.line;
        line.gameObject.layer=layer;
        line.startWidth=width;
        line.endWidth=width*.09f;
        line.startColor=tint;
        line.endColor=new Color(tint.r,tint.g,tint.b,0);
        line.enabled=kind==Effect.Line || kind==Effect.Fragment;
        return ref item;
    }

    private void Draw(Vector3 from,Vector3 end,Color tint,float width,float lifetime,bool fragment=false)
    {
        ref Streak item=ref Begin(fragment ? Effect.Fragment : Effect.Line,tint,width,lifetime);
        item.origin=from;
        item.velocity=fragment ? end : Vector3.zero;
        item.line.SetPosition(0,from);
        item.line.SetPosition(1,fragment ? from+end*.01f : end);
    }

    // ShotTrace owns the hit point. Only the near end follows the moving bore.
    // Defer projection until both lenses and the recoil transform are final.
    public void Trace(Transform muzzle,Vector3 point,Color color,bool heavy)
    {
        color=Color.Lerp(color,heavy?new Color(1,.69f,.401f):new Color(.78f,.845f,1),.54f);
        color.a=heavy ? .428f : .625f;
        ref Streak item=ref Begin(Effect.Trace,color,heavy?.011f:.016f,.047f);
        item.socket=muzzle;
        item.line.SetPosition(1,point);
        item.origin=point;
    }

    public void Flash(PrismRig model,bool heavy)
    {
        lightSocket=model.Muzzle;
        lamp.color=heavy ? new Color(1,.464f,.13f) : model.Magnetic ? new Color(.22f,.94f,1) : new Color(.65f,.825f,1);
        if(residue)
        {
            if(heavy)
            {
                residue.Fire(model,model.LeftRail,lamp.color,true);
                residue.Fire(model,model.RightRail,lamp.color,true);
            }
            else residue.Fire(model,model.Muzzle,lamp.color,false);
        }
        flashUntil=Time.time+.045f;
        int lobes=heavy ? 14 : 9;
        for (int i=0;i<lobes;i++)
        {
            var socket=heavy ? (i%2==0 ? model.LeftRail : model.RightRail) : model.Muzzle;
            int spoke=heavy ? i/2 : i;
            float theta=(spoke+Time.frameCount*.1f)*2.39996f+(heavy && i%2==1 ? 1.12f : 0f);
            // One hotter axial jet per outlet with alternating short tongues.
            // Keep all offsets in the corrected Unity rig basis, never FBX axes.
            float growth=.5f+.5f*Mathf.Cos(theta*3.02f+Time.frameCount*.061f);
            float radius=spoke==0 ? 0f : .021f+.053f*growth;
            float length=spoke==0 ? (heavy?.195f:.168f) : .039f+.099f*(1-growth)+.03f*(spoke%2);
            var color=Color.Lerp(lamp.color,new Color(1,.926f,.816f),spoke==0?.85f:.23f);
            color.a=(spoke==0?.97f:.658f)*(GameSettings.Current.reducedMotion?.54f:1f);
            ref Streak item=ref Begin(Effect.Flash,color,spoke==0?.049f:.013f+.025f*growth,.039f,PrismRig.Layer);
            item.socket=socket;
            item.axis=model.transform;
            item.velocity=new Vector3(Mathf.Cos(theta)*radius,Mathf.Sin(theta)*radius,length);
        }
    }

    private bool Place(ref Streak item,float age)
    {
        if (!item.socket || !item.socket.gameObject.activeInHierarchy) return false;
        var from=OperatorCamera.Socket(item.socket).position;
        var line=item.line;
        if (item.kind==Effect.Flash)
        {
            if (!item.axis) return false;
            line.gameObject.layer=OperatorCamera.IsThirdPerson?0:PrismRig.Layer;
            line.SetPosition(0,from);
            line.SetPosition(1,from+OperatorCamera.Socket(item.axis).TransformDirection(item.velocity)*(.91f+.44f*age));
        }
        else if(OperatorCamera.IsThirdPerson)
        {
            if(Vector3.Dot(item.origin-from,world.transform.forward)<.025f)return false;
            line.SetPosition(0,from);
        }
        else
        {
            // The weapon camera uses 78/53 degrees. The world lens depends on
            // settings and ADS. Match projected pixels, preserving the depth and
            // the original impact. Do not draw a backward trace through a wall.
            Vector3 pixel=optics.WorldToScreenPoint(from);
            if (pixel.z<=optics.nearClipPlane) return false;
            pixel.z=Mathf.Max(pixel.z,world.nearClipPlane+.001f);
            Vector3 start=world.ScreenToWorldPoint(pixel);
            if (Vector3.Dot(item.origin-start,world.transform.forward)<.06f) return false;
            line.SetPosition(0,start);
        }
        line.enabled=true;
        return true;
    }

    public void EnemyFire(Vector3 point,Vector3 aim)
    {
        Draw(point,aim,new Color(1,.263f,.064f,.81f),.048f,.083f);
        Impact(point,(aim-point).normalized,false,3);
    }

    public void Impact(Vector3 p,Vector3 normal,bool armor,int count=7)
    {
        if(normal.sqrMagnitude<.00001f)return;
        var rot = Quaternion.LookRotation(normal);
        if(residue && count>=6)residue.Contact(p,normal,armor);
        var tint = armor ? new Color(1f,.46f,.112f) : new Color(1f,.744f,.361f);
        for (int i=0;i<count;i++)
        {
            float angle = i*2.4f+Time.frameCount+.6f*Mathf.Sin(i*4f+Time.time);
            float radial = 1.59f+(i%3)*1.31f;
            Vector3 velocity = rot*new Vector3(radial*Mathf.Cos(angle), radial*Mathf.Sin(angle),1.05f+(i%4)*.52f);
            var hot=i%4==1?new Color(.76f,.856f,1):tint;
            Draw(p+normal*.012f,velocity,hot,.011f+.0045f*(i%3),.112f+.035f*((i+Time.frameCount)%4),true);
        }
    }
    public void Beam(Vector3 origin,Vector3 point)
    {
        Draw(origin,point,new Color(1,.16f,.027f,.93f),.192f,.17f);
        Draw(origin,point,new Color(1,.82f,.54f,.98f),.075f,.11f);
        Impact(origin,(point-origin).normalized,true,10);
    }
    public void Rupture(Vector3 point,bool main)
    {
        int count=main?47:22;
        for(int j=0;j<count;++j)
        {
            float a=j*2.39996f;
            float y=(j+.5f)/count;
            float x=Mathf.Sqrt(1-y*y);
            var dir=new Vector3(x*Mathf.Cos(a),y,x*Mathf.Sin(a));
            float speed=(2.2f+(j*37%13)*.36f)*(main?1.4f:1f);
            var tint=j%7==0?new Color(.37f,.82f,1):j%2==1?new Color(1,.28f,.054f):new Color(1,.77f,.17f);
            Draw(point+dir*.09f,dir*speed,tint,main?.052f:.032f,.22f+(j%9)*.064f,true);
        }
    }

    public void Scan(Vector3 origin)
    {
        center = origin+Vector3.up*.08f;
        scanAt=Time.time;
        ring.enabled=true;
        ring.startWidth=ring.endWidth=.07f;
    }
    private void LateUpdate()
    {
        if (Application.isPlaying && Time.deltaTime>0 && lamp && ring) RenderFrame(Time.time);
    }

    private void RenderFrame(float now)
    {
        bool lit=now<flashUntil && lightSocket && lightSocket.gameObject.activeInHierarchy;
        if (lit)
        {
            lamp.transform.position=OperatorCamera.Socket(lightSocket).position;
            lamp.intensity=(GameSettings.Current.reducedMotion ? 1.15f : 3.4f)*Mathf.Sqrt(Mathf.Clamp01((flashUntil-now)/.045f));
        }
        else lightSocket=null;
        if (lamp.enabled!=lit) lamp.enabled=lit;
        if (ring.enabled)
        {
            float t = Mathf.Clamp01((now-scanAt)/1.1f);
            ring.transform.position=center;
            ring.transform.localScale=Vector3.one*(.12f+34*t);
            ring.startColor=ring.endColor=new Color(.17f,.92f,1f,1-t*t);
            if (t>=1) ring.enabled=false;
        }
        for (int i=0;i<pool.Length;i++)
        {
            ref Streak streak=ref pool[i];
            if (streak.duration<=0) continue;
            var line = streak.line;
            float t=now-streak.started;
            if (t>=streak.duration ||
                ((streak.kind==Effect.Flash || streak.kind==Effect.Trace) && !Place(ref streak,t/streak.duration)))
            {
                line.enabled=false;
                streak.duration=0;
                streak.socket=streak.axis=null;
                continue;
            }
            var tint=streak.tint;
            tint.a*=1-t/streak.duration;
            line.startColor=tint;
            if (streak.kind!=Effect.Fragment) continue;
            var end=streak.origin+streak.velocity*t+Physics.gravity*(.5f*t*t);
            Vector3 momentum=streak.velocity+Physics.gravity*t;
            float exposure=Mathf.Min(.025f,.005f+t);
            line.SetPosition(0,end);
            line.SetPosition(1,end-momentum*exposure);
        }
    }
#if UNITY_EDITOR || TIDE_QA
    // Compare final renderer vertices in pixels on both lenses. A heavy shot
    // needs at least one live trace and flash on each of its two outlets.
    public bool CheckBoresForProbe(PrismRig rig,bool heavy,out int flashes,out int traces,out float maxPixels)
    {
        flashes=traces=0;
        maxPixels=0;
        int lightMask=0,trailMask=0;
        for (int i=0;i<pool.Length;i++)
        {
            ref Streak s=ref pool[i];
            if (s.duration<=0 || !s.line.enabled || (s.kind!=Effect.Flash && s.kind!=Effect.Trace)) continue;
            int bit=s.socket==rig.LeftRail ? 1 : s.socket==rig.RightRail ? 2 : s.socket==rig.Muzzle ? 4 : 0;
            if (bit==0 || !s.socket) return false;
            if (s.kind==Effect.Trace)
            {
                traces++;
                trailMask|=bit;
                if ((s.line.GetPosition(1)-s.origin).sqrMagnitude>1e-10f) return false;
            }
            else { flashes++; lightMask|=bit; }
            var lens=s.kind==Effect.Trace ? world : optics;
            Vector2 expected=optics.WorldToScreenPoint(s.socket.position);
            Vector2 actual=lens.WorldToScreenPoint(s.line.GetPosition(0));
            maxPixels=Mathf.Max(maxPixels,Vector2.Distance(actual,expected));
        }
        int required=heavy ? 3 : 4;
        return lightMask==required && trailMask==required && lamp.enabled &&
            (lamp.transform.position-rig.Muzzle.position).sqrMagnitude<1e-9f && maxPixels<.1f;
    }
#endif
#if UNITY_EDITOR
    public void SeekForProbe(float elapsed) => RenderFrame(Time.time+elapsed);
#endif
}

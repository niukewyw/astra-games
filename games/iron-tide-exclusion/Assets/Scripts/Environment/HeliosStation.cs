using UnityEngine;

[DisallowMultipleComponent]
public sealed class HeliosStation : MonoBehaviour
{
    [SerializeField] private GameObject northGate;
    [SerializeField] private Transform[] impellers;
    [SerializeField] private float rpm = 9f;
    [SerializeField] private Transform spawn;
    [SerializeField] private Transform[] supplyLocations;
    public Transform[] Supplies => supplyLocations;
    [SerializeField] private Transform shutter;
    [SerializeField] private MeshRenderer lockSignal, corePulse, liftSignal;
    private MaterialPropertyBlock values;
    private static readonly int Glow = Shader.PropertyToID("_EmissionColor");
    private static readonly int Tint = Shader.PropertyToID("_Color");
    private static readonly Color Ready = new Color(.085f,.93f,.55f);
    private static readonly Color Closed = new Color(1f,.36f,.044f);
    private float openAt = -1f, nextPulse;
    private Vector3 closedPosition;
    private Vector3[] axes;
    public GameObject NorthGate => northGate;
    public Transform Spawn => spawn;

    public void UnlockGate(bool immediate = false)
    {
        if (openAt >= 0f) return;
        openAt = Time.time - (immediate ? 1f : 0f);
        moving = !immediate;
        if (immediate) shutter.localPosition = closedPosition + Vector3.up * 3.23f;
        Illuminate(lockSignal,Ready);
    }
    private bool moving;
    private void Illuminate(Renderer surface, Color color, float boost = 1.1f)
    {
        values.Clear();
        values.SetColor(Tint,color*.65f);
        values.SetColor(Glow,color*boost);
        surface.SetPropertyBlock(values);
    }

#if UNITY_EDITOR
    public void BindSystems(Transform movingLeaf,MeshRenderer signal,MeshRenderer core,MeshRenderer lift)
    {
        shutter = movingLeaf;
        lockSignal = signal;
        corePulse = core;
        liftSignal = lift;
    }

    public void Configure(GameObject gate, Transform[] fans, Transform entry, Transform[] supply)
    {
        northGate = gate;
        impellers = fans;
        spawn = entry;
        supplyLocations=supply;
    }
#endif
    // Cladding sits in front of the structural collision used by movement,
    // shooting and navigation. Give the spectator lens its own clearance,
    // derived from the installed panels. The two northern portals stay open.
    private static HeliosStation live;
    private Bounds[] cladding;
    private void OnEnable()=>live=this;
    private void OnDisable(){if(live==this)live=null;}

    internal static float CameraReach(Vector3 origin,Vector3 direction,float length,float radius)
    {
        if(!live)return length;
        if(live.cladding==null)live.cladding=Survey(live.transform);
        return Limit(live.cladding,origin,direction,length,radius);
    }

    internal static Bounds[] Survey(Transform station)
    {
        var shell=station.Find("01  Pressure shell");
        if(!shell)return System.Array.Empty<Bounds>();
        var faces=new System.Collections.Generic.List<Bounds>();
        foreach(Transform node in shell)
        {
            var name=node.name;
            if(!name.StartsWith("FoundryHab",System.StringComparison.Ordinal) &&
               !name.StartsWith("FoundryWall",System.StringComparison.Ordinal))continue;
            var panels=node.GetComponentsInChildren<MeshRenderer>();
            if(panels.Length==0)continue;
            var bounds=panels[0].bounds;
            for(int i=1;i<panels.Length;i++)bounds.Encapsulate(panels[i].bounds);
            // Service lockers on the two side walls have their own physical
            // volumes. Do not project a locker across six metres of wall.
            if(name is "FoundryHabTrauma" or "FoundryHabPower")
            {
                var lo=bounds.min;
                var hi=bounds.max;
                if(node.forward.x>.99f)hi.x=Mathf.Min(hi.x,node.position.x+.30f);
                if(node.forward.x<-.99f)lo.x=Mathf.Max(lo.x,node.position.x-.30f);
                bounds.SetMinMax(lo,hi);
            }
            faces.Add(bounds);
        }
        return faces.ToArray();
    }

    internal static float Limit(Bounds[] panels,Vector3 origin,Vector3 axis,float length,float radius)
    {
        var ray=new Ray(origin,axis);
        float farthest=length+radius*Mathf.Sqrt(3);
        for(int i=0;i<panels.Length;i++)
        {
            var trim=panels[i];
            if(trim.SqrDistance(origin)>farthest*farthest)continue;
            trim.Expand(2*radius);
            if(trim.Contains(origin))return 0;
            if(trim.IntersectRay(ray,out float reach))
                length=Mathf.Min(length,Mathf.Max(0,reach-.016f));
        }
        return length;
    }

    private void Awake()
    {
        values = new MaterialPropertyBlock();
        WorkshopAnchor.Pin(shutter);
        closedPosition = shutter.localPosition;
        Illuminate(lockSignal,Closed);
        Illuminate(liftSignal,Ready);
        axes = new Vector3[impellers.Length];
        for (int i = 0; i < impellers.Length; i++)
        {
            Vector3 size = impellers[i].GetComponent<MeshFilter>().sharedMesh.bounds.size;
            axes[i] = size.x < size.y && size.x < size.z ? Vector3.right : size.y < size.z ? Vector3.up : Vector3.forward;
        }
    }
    private void Update()
    {
        if (Time.deltaTime <= 0f) return;
        if (moving)
        {
            float u = Mathf.Clamp01((Time.time-openAt)/.72f);
            shutter.localPosition = closedPosition + Vector3.up * (3.23f * Mathf.SmoothStep(0,1,u));
            if (u >= 1f) moving = false;
        }
        if (Time.time >= nextPulse)
        {
            float charge = .86f + .31f * Mathf.Sin(Time.time*2.53f);
            Illuminate(corePulse, new Color(.035f,.74f,1f), charge);
            nextPulse = Time.time + 1f/30f;
        }
        float spin = Time.deltaTime * (GameSettings.Current.reducedMotion ? 1f : 6f);
        for (int i = 0; i < impellers.Length; i++)
            impellers[i].Rotate(axes[i], (rpm + .45f * (i % 3)) * spin, Space.Self);
    }
}

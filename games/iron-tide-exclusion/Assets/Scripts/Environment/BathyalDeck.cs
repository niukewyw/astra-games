using System;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>Authored pressure hall. Geometry and control anchors share the
/// survey captured from the editable Blender source.</summary>
[DisallowMultipleComponent]
public sealed class BathyalDeck : MonoBehaviour
{
    [Serializable]
    public struct Drifter
    {
        public Renderer Body;
        public Vector4 Motion;
        public bool IsSchool;
    }

    [SerializeField] private Transform entry,mechanism,bell,truck,falls;
    [SerializeField] private Renderer register;
    [SerializeField] private Transform[] supplies,rotors;
    [SerializeField] private BoxCollider[] switches;
    [SerializeField] private MareDeck.Patrol[] guards;
    [SerializeField] private Vector3[] reserves,zones,tunnel;
    [SerializeField] private float height;
    [SerializeField] private Drifter[] subjects;

    public Transform Entry => entry;
    public Transform[] Supplies => supplies;
    public MareDeck.Patrol[] Guards => guards;
    public Vector3[] Reserves => reserves;
    public Vector3[] Zones => zones;
    public Vector3[] Culvert => tunnel;
    public Transform Mechanism => mechanism;
    public Transform Bell => bell;
    public Transform Truck => truck;
    public Transform Falls => falls;
    public Renderer Register => register;
    public BoxCollider[] Consoles => switches;
    public Transform[] Rotors => rotors;
    public Drifter[] Subjects => subjects;
    public float Height => height;

    public static Vector3 ReferenceEye => new Vector3(0,1.62f,-15);
    public static void ConfigureReference(Camera camera,bool rear)
    {
        if(!camera)throw new ArgumentNullException(nameof(camera));
        camera.transform.SetPositionAndRotation(ReferenceEye,
            Quaternion.Euler(rear?.44977629f:-3.2093929f,rear?180f:0,0));
        camera.orthographic=false;
        camera.fieldOfView=Camera.HorizontalToVerticalFieldOfView(76f,camera.aspect);
        camera.farClipPlane=248f;
    }
    public void ValidateDeck()
    {
        if(!entry || supplies==null || supplies.Length!=2 || !supplies[0] || !supplies[1] ||
           guards==null || guards.Length!=8 || reserves==null || reserves.Length!=15 || zones==null || zones.Length!=3 ||
           tunnel==null || tunnel.Length!=5)throw new InvalidOperationException("Incomplete Bathyal layout");
        foreach(var post in guards)
            if(string.IsNullOrEmpty(post.id) || post.points==null || post.points.Length!=3)
                throw new InvalidOperationException("Incomplete Bathyal patrol");
        if(!bell || !truck || !mechanism || !falls || !register || rotors==null || rotors.Length!=3 ||
           switches==null || switches.Length!=2 || Array.Exists(rotors,r=>!r) || Array.Exists(switches,r=>!r) ||
           Vector3.Distance(bell.position,mechanism.position)>.001f ||
           Mathf.Abs(falls.position.y-truck.position.y-6.585f)>.001f || Mathf.Abs(height-3.64f)>.001f)
            throw new InvalidOperationException("Bathyal winch datum mismatch");
        if(subjects==null || subjects.Length!=20 || Array.Exists(subjects,b=>!b.Body || b.Motion.x<=0))
            throw new InvalidOperationException("Missing deep-water life");
    }
#if UNITY_EDITOR
    public void Author(Transform start,Transform[] lockers,MareDeck.Patrol[] posts,Vector3[] arrival,Vector3[] anchors,
        Transform load,Transform shell,Transform block,Transform rope,Transform[] fans,BoxCollider[] controls,
        Renderer lights,float stroke,Vector3[] passage,Drifter[] marine)
    {
        entry=start; supplies=lockers; guards=posts; reserves=arrival; zones=anchors;
        mechanism=load; bell=shell; truck=block; falls=rope; rotors=fans; switches=controls;
        register=lights; height=stroke; tunnel=passage; subjects=marine;
        ValidateDeck();
    }
#endif

    private void Awake()
    {
        if(SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null)return;
        int channel=Shader.PropertyToID("_Creature");
        var properties=new MaterialPropertyBlock();
        foreach(var swimmer in subjects)
        {
            properties.SetVector(channel,swimmer.Motion);
            swimmer.Body.SetPropertyBlock(properties);
            // The vertex shader moves each tail and school beyond its bind pose.
            var bound=swimmer.Body.localBounds;
            bound.Expand(swimmer.IsSchool?26f:2.52f);
            swimmer.Body.localBounds=bound;
        }
    }
}

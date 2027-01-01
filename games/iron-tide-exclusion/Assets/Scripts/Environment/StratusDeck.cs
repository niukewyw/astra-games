using System;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class StratusDeck : MonoBehaviour
{
    [SerializeField] private Transform entry, gimbal, rotor;
    [SerializeField] private Transform[] supplies;
    [SerializeField] private Renderer heart, register;
    [SerializeField] private SphereCollider field;
    [SerializeField] private MareDeck.Patrol[] guards;
    [SerializeField] private Vector3[] reserves, zones;
    [SerializeField] private Vector3 axis;
    [SerializeField] private Material discharge;

    public Transform Entry => entry;
    public Transform[] Supplies => supplies;
    public MareDeck.Patrol[] Guards => guards;
    public Vector3[] Reserves => reserves;
    public Vector3[] Zones => zones;
    public Transform Gimbal => gimbal;
    public Transform Rotor => rotor;
    public Renderer Heart => heart;
    public Renderer Register => register;
    public Vector3 Axis => axis;
    public Material Discharge => discharge;
    public SphereCollider Field => field;

    // Both studies share one tripod. Rotate about the vertical before pitching down.
    public static Vector3 ReferenceEye => new Vector3(0f,1.62f,-14f);
    public static void ConfigureReference(Camera camera,bool entrance)
    {
        if(!camera)throw new ArgumentNullException(nameof(camera));
        camera.transform.SetPositionAndRotation(ReferenceEye,Quaternion.Euler(.67f,entrance?180f:0f,0));
        camera.orthographic=false;
        camera.fieldOfView=Camera.HorizontalToVerticalFieldOfView(76f,camera.aspect);
        camera.farClipPlane=440f;
    }

#if UNITY_EDITOR
    public void Author(Transform start,Transform[] lockers,MareDeck.Patrol[] posts,Vector3[] reinforcements,
        Vector3[] sites,Transform frame,Vector3 polar,Transform fan,Renderer orb,Renderer rim,SphereCollider target,Material channel)
    {
        entry=start; supplies=lockers; guards=posts; reserves=reinforcements; zones=sites;
        gimbal=frame; axis=polar.normalized; rotor=fan; heart=orb; register=rim; field=target; discharge=channel;
        ValidateDeck();
    }
#endif
    public void ValidateDeck()
    {
        if(!entry || supplies==null || supplies.Length!=2 || !supplies[0] || !supplies[1] ||
           guards==null || guards.Length!=8 || reserves==null || reserves.Length!=15 || zones==null || zones.Length!=3)
            throw new InvalidOperationException("Incomplete Stratus layout");
        foreach(var post in guards)
            if(string.IsNullOrEmpty(post.id) || post.points==null || post.points.Length<2)
                throw new InvalidOperationException("Incomplete Stratus patrol");
        if(!discharge || !gimbal || !rotor || !register || !heart || !field || axis.sqrMagnitude<.99f ||
            Vector3.Distance(heart.bounds.center,field.transform.position)>.01f ||
            Vector3.Distance(gimbal.position,field.transform.position)>.01f)
            throw new InvalidOperationException("Check the collector axis and field centre");
    }
}

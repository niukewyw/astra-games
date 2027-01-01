using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// A mechanical module on the existing left cuff. Receives accepted event ages
/// only. No animation layers, input handling or weapon-side state transitions.
/// </summary>
[DisallowMultipleComponent]
public sealed class PrismWrist : MonoBehaviour
{
    private static readonly int Emission=Shader.PropertyToID("_EmissionColor");
    private readonly Color32[] colors=new Color32[32];
    private MaterialPropertyBlock block;
    private Joint left, right, diaphragm, halo;
    private MeshRenderer wave, link, ring, heatL, heatR;
    private Mesh meter;
    private int previousMode=-1, previousCells=-1;
    private float previousGlow=-1f, previousHeat=-1f;
    public int Cells { get; private set; }
    public bool Linking { get; private set; }
    public float Opening { get; private set; }
    public float Extension { get; private set; }

    private readonly struct Joint
    {
        private readonly Transform part;
        private readonly Vector3 home, travel, axis;
        private readonly Quaternion rotation;
        internal Joint(Transform node,Transform reference,Vector3 delta,Vector3 spin)
        {
            part=node;
            home=node.localPosition;
            rotation=node.localRotation;
            travel=node.parent.InverseTransformVector(reference.TransformVector(delta));
            axis=node.InverseTransformDirection(reference.TransformDirection(spin));
        }
        internal void Move(float distance,float angle)
            => part.SetLocalPositionAndRotation(home+travel*distance,rotation*Quaternion.AngleAxis(angle,axis));
    }

    public static PrismWrist Mount(Transform gun,Transform forearm,Transform palm,Material coating)
    {
        var device=new GameObject("W-8 wrist coupler").AddComponent<PrismWrist>();
        // Same dorsal reference vector as the glove source. The child follows
        // the forearm bone even while the palm folds around a free magazine.
        var fwd=(palm.position-forearm.position).normalized;
        var right=Vector3.Cross(gun.TransformDirection(new Vector3(-.42f,1.55f,-.52f)),fwd).normalized;
        var up=Vector3.Cross(fwd,right).normalized;
        device.transform.SetPositionAndRotation(palm.position-fwd*.062f+up*.05342f,
            Quaternion.LookRotation(fwd,up));
        device.transform.SetParent(forearm,true);
        device.Build(coating);
        foreach (var part in device.GetComponentsInChildren<Transform>(true))
            part.gameObject.layer=PrismRig.Layer;
        return device;
    }

    private void Build(Material coating)
    {
        block=new MaterialPropertyBlock();
        var asset=Resources.Load<GameObject>("WristPulse");
        if (!asset || !coating) throw new InvalidOperationException("Missing W-8 surface or assembly");
        var visual=Instantiate(asset,transform,false).transform;
        visual.name="WristPulse";
        var map=new Dictionary<string,Transform>(28);
        foreach (var child in visual.GetComponentsInChildren<Transform>(true)) map[child.name]=child;
        // Register the exported basis explicitly. Authored FBX object scales
        // and bone pre-rotations need not match the two imported gun rigs.
        var origin=map["Zero"];
        var fwd=map["Along"].position-origin.position;
        var up=map["Up"].position-origin.position;
        if (fwd.sqrMagnitude<.000001f || up.sqrMagnitude<.000001f)
            throw new InvalidOperationException("Invalid W-8 frame");
        var basis=Quaternion.LookRotation(fwd,up);
        visual.localScale*=.05f/fwd.magnitude;
        visual.rotation=transform.rotation*Quaternion.Inverse(basis)*visual.rotation;
        visual.position+=transform.position-origin.position;
        if (Vector3.Dot(map["Across"].position-origin.position,transform.right)<.049f)
            throw new InvalidOperationException("Inverted W-8 attachment");
        foreach (var surface in visual.GetComponentsInChildren<MeshRenderer>(true))
        {
            surface.sharedMaterial=coating;
            surface.shadowCastingMode=ShadowCastingMode.Off;
            surface.receiveShadows=false;
        }
        left=new Joint(map["VaneL"],transform,new Vector3(-.0011f,.0004f,0),Vector3.forward);
        right=new Joint(map["VaneR"],transform,new Vector3(.0011f,.0004f,0),Vector3.forward);
        diaphragm=new Joint(map["Diaphragm"],transform,Vector3.up,Vector3.forward);
        halo=new Joint(map["Halo"],transform,Vector3.zero,Vector3.up);
        wave=map["Wave_Mesh"].GetComponent<MeshRenderer>();
        link=map["Link_Mesh"].GetComponent<MeshRenderer>();
        ring=map["Halo_Mesh"].GetComponent<MeshRenderer>();
        heatL=map["HeatL_Mesh"].GetComponent<MeshRenderer>();
        heatR=map["HeatR_Mesh"].GetComponent<MeshRenderer>();
        BuildMeter(map["MeterOrigin"],map["MeterRight"],map["MeterTop"]);
        Set(10f,10f,0f,false);
    }

    private void BuildMeter(Transform center,Transform rightEdge,Transform top)
    {
        var o=transform.InverseTransformPoint(center.position);
        var x=transform.InverseTransformPoint(rightEdge.position)-o;
        var y=transform.InverseTransformPoint(top.position)-o;
        var vertices=new Vector3[32];
        var triangles=new int[48];
        for (int i=0;i<8;i++)
        {
            int a=i*4;
            Vector3 start=o+x*(-.992f+.25f*i)-y*.85f;
            Vector3 dx=x*.192f, dy=y*1.70f+x*.042f;
            vertices[a]=start;
            vertices[a+1]=start+dx;
            vertices[a+2]=start+dx+dy;
            vertices[a+3]=start+dy;
            int k=i*6;
            triangles[k]=a; triangles[k+1]=a+2; triangles[k+2]=a+1;
            triangles[k+3]=a; triangles[k+4]=a+3; triangles[k+5]=a+2;
        }
        meter=new Mesh { name="W-8 accumulator" };
        meter.MarkDynamic();
        meter.vertices=vertices;
        meter.triangles=triangles;
        meter.uv=new Vector2[32];
        meter.RecalculateBounds();
        gameObject.AddComponent<MeshFilter>().sharedMesh=meter;
        var plate=gameObject.AddComponent<MeshRenderer>();
        plate.sharedMaterial=Resources.Load<Material>("RuntimeSprites");
        plate.shadowCastingMode=ShadowCastingMode.Off;
        plate.receiveShadows=false;
    }

    private static float Ramp(float a,float b,float t) => Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(a,b,t));
    private static float Envelope(float t,float rise,float hold,float tail)
        => Ramp(0f,rise,t)*(1f-Ramp(hold,tail,t));

    // The input has already been accepted by the gameplay object. Simultaneous
    // device and pulse actions share the aperture, with the pulse taking priority
    // during its initial flash. Neither one interrupts a weapon animation.
    public void Set(float pulseAge,float deviceAge,float remaining,bool reducedMotion)
    {
        bool firing=pulseAge>=0f && pulseAge<.89f;
        Linking=deviceAge>=0f && deviceAge<.73f && (!firing || pulseAge>.33f);
        float pulse=firing ? Envelope(pulseAge,.108f,.43f,.89f) : 0f;
        float handshake=Linking ? Envelope(deviceAge,.084f,.33f,.65f) : 0f;
        float cone=firing ? Envelope(pulseAge,.094f,.142f,.36f) : 0f;
        float response=Linking ? Envelope(deviceAge,.104f,.14f,.26f)
            +Envelope(deviceAge-.27f,.07f,.142f,.29f) : 0f;
        float distance=reducedMotion ? .56f : 1f;
        Opening=Mathf.Max(pulse,.40f*handshake)*distance;
        Extension=Mathf.Max(cone,.43f*response)*.0054f*distance;
        left.Move(Opening,-48f*Opening);
        right.Move(Opening,48f*Opening);
        diaphragm.Move(Extension,0f);
        float spin=firing ? 92f*Envelope(pulseAge,.27f,.34f,.89f) : 0f;
        halo.Move(0f,reducedMotion ? 0f : spin);
        wave.forceRenderingOff=Linking;
        link.forceRenderingOff=!Linking;
        Cells=8-Mathf.CeilToInt(Mathf.Clamp(remaining,0f,8f));
        float flash=firing ? 1f-Ramp(.036f,.31f,pulseAge) : 0f;
        float glow=(Cells==8 ? 1.85f : .27f+Cells*.105f)+flash*5.4f+response*3.8f;
        float heat=firing ? Envelope(pulseAge,.09f,.37f,.83f)*3.2f : 0f;
        Paint(glow,heat);
        UpdateMeter(firing && pulseAge<.12f ? 2 : Linking ? 1 : 0);
    }

    private void Paint(float brightness,float warmth)
    {
        if (!Mathf.Approximately(previousGlow,brightness))
        {
            previousGlow=brightness;
            block.SetColor(Emission,new Color(brightness*.83f,brightness,brightness*1.2f,1f));
            wave.SetPropertyBlock(block);
            ring.SetPropertyBlock(block);
            block.SetColor(Emission,new Color(brightness*1.35f,brightness,.53f,1f));
            link.SetPropertyBlock(block);
        }
        if (!Mathf.Approximately(previousHeat,warmth))
        {
            previousHeat=warmth;
            block.SetColor(Emission,new Color(warmth,warmth*.61f,warmth*.24f,1f));
            heatL.SetPropertyBlock(block);
            heatR.SetPropertyBlock(block);
        }
    }

    private void UpdateMeter(int mode)
    {
        if (previousCells==Cells && previousMode==mode) return;
        previousMode=mode;
        previousCells=Cells;
        for (int i=0;i<8;i++)
        {
            var ink=mode==2 ? new Color32(226,255,255,255) :
                mode==1 ? new Color32(255,184,54,255) :
                i<Cells ? new Color32(59,245,255,255) : new Color32(42,75,95,255);
            for (int j=0;j<4;j++) colors[4*i+j]=ink;
        }
        meter.colors32=colors;
    }

    private void OnDestroy()
    {
        if (!meter) return;
        if (Application.isPlaying) Destroy(meter);
        else DestroyImmediate(meter);
    }
}

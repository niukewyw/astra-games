using UnityEngine;
using UnityEngine.Rendering;

// One optional display for a committed attack. Navigation, hit tests and sound
// belong to the actor and continue unchanged on a null graphics device.
[DefaultExecutionOrder(155),DisallowMultipleComponent]
internal sealed class MantleWarning : MonoBehaviour
{
    private EnemyAI actor;
    private Transform orb;
    private MantleSector sector;
    private MantleWave wave;
    private Mesh geometry;
    private MeshRenderer surface;
    private int sequence;
    private bool locked,eyeClear;
    private float eyeCheckAt;

    internal static void Attach(EnemyAI actor,Transform orb)
    {
        if(!actor || !Application.isPlaying || SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null)return;
        if(actor.TryGetComponent<MantleWarning>(out var existing))
        {
            existing.orb=orb;
            return;
        }
        var cue=actor.gameObject.AddComponent<MantleWarning>();
        cue.actor=actor;
        cue.orb=orb;
        actor.Killed+=cue.Hide;
    }

    private void Open()
    {
        sector=new MantleSector(actor.MantleReach,actor.MantleBlocked);
        wave=new MantleWave(sector);
        geometry=new Mesh {name="Mantle pressure contours"};
        geometry.MarkDynamic();
        geometry.vertices=wave.Points;
        geometry.colors32=wave.Colors;
        geometry.uv=new Vector2[wave.Points.Length];
        float extent=2*EnemyAI.MantleRange+.4f;
        geometry.bounds=new Bounds(Vector3.up*.55f,new Vector3(extent,3.6f,extent));
        var drawing=new GameObject("Mantle pressure");
        drawing.transform.SetParent(transform,false);
        drawing.AddComponent<MeshFilter>().sharedMesh=geometry;
        surface=drawing.AddComponent<MeshRenderer>();
        surface.sharedMaterial=Resources.Load<Material>("RuntimeSprites");
        surface.shadowCastingMode=ShadowCastingMode.Off;
        surface.receiveShadows=false;
        surface.lightProbeUsage=LightProbeUsage.Off;
        surface.reflectionProbeUsage=ReflectionProbeUsage.Off;
        surface.motionVectorGenerationMode=MotionVectorGenerationMode.ForceNoMotion;
        surface.enabled=false;
    }

    private void LateUpdate()
    {
        if(!actor || !actor.isActiveAndEnabled || actor.State==EnemyState.Dead ||
            MissionDirector.IsGameOver || ProductMenuController.IsTitle)
        {
            Hide();
            return;
        }
        if(ProductMenuController.IsPaused || Time.deltaTime<=0f)return;
        bool charging=actor.MantleThreat;
        float age=actor.MantleStrikeAge;
        if(!charging && (age<0 || age>=MantleBeat.Afterglow))
        {
            if(locked)Hide();
            return;
        }
        var signal=new MantleBeat(charging,actor.MantleProgress,age,GameSettings.Current.reducedMotion);
        if(!geometry)Open();
        if(!locked || actor.MantleSequence!=sequence)
        {
            if(!sector.Lock(actor.MantleOrigin,actor.MantleDirection,Time.time))
            {
                Hide();
                return;
            }
            sequence=actor.MantleSequence;
            locked=true;
            eyeCheckAt=0;
        }
        else if(!signal.Fired)sector.Refresh(Time.time);

        // The floor pattern remains anchored when the body recoils. Only the
        // two small crescents follow the pupil. Keep them behind close cover.
        var eye=orb?orb.position:sector.Origin+sector.Forward*.398f+Vector3.up*1.23f;
        if(Time.time>=eyeCheckAt)
        {
            eyeCheckAt=Time.time+.09f;
            eyeClear=!Physics.CheckSphere(eye+sector.Forward*.082f,.154f,
                RuntimeNavMeshBuilder.GeometryMask,QueryTriggerInteraction.Ignore);
        }
        wave.Build(signal,eye,eyeClear);
        surface.enabled=wave.Vertices>0;
        if(!surface.enabled)return;
        surface.transform.SetPositionAndRotation(sector.Origin,Quaternion.identity);
        geometry.SetVertices(wave.Points,0,wave.Points.Length,MeshUpdateFlags.DontRecalculateBounds);
        geometry.SetColors(wave.Colors,0,wave.Colors.Length,MeshUpdateFlags.DontRecalculateBounds);
        geometry.SetTriangles(wave.Triangles,0,wave.Indices,0,false);
    }

    private void Hide()
    {
        locked=false;
        if(surface)surface.enabled=false;
    }

    private void OnDisable()=>Hide();

    private void OnDestroy()
    {
        if(actor)actor.Killed-=Hide;
        if(surface)Destroy(surface.gameObject);
        if(geometry)Destroy(geometry);
    }
}

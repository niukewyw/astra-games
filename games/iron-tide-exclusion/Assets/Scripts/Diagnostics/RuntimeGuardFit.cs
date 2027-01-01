#if TIDE_QA
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

// Headless held-object survey. Supply a guard or beacon log to the
// corresponding Tools/Atelier/*/contact.py.
// The optional -maulskin records CPU skinning for both gloves in hammer space.
[DefaultExecutionOrder(206)]
internal sealed class RuntimeGuardFit : MonoBehaviour
{
    private static readonly Vector3 Origin=new Vector3(50,4,155);
    private OperatorAction inputs;
    private PlayerController pilot;
    private Transform wall;
    private bool record,steady,throws,hammer;
    private string Label=>hammer?"MAULFIT":throws?"BEACONFIT":"GUARDFIT";
    private int epoch,samples,bad;
    private RuntimeMaulSkin gloves;
    private float startStep;
    private readonly Dictionary<Mesh,int> geometry=new Dictionary<Mesh,int>();
    private readonly List<MeshFilter> pieces=new List<MeshFilter>();
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"-guardfitprobe")>=0)
            new GameObject("Guard motion and clearance").AddComponent<RuntimeGuardFit>();
        else if(Array.IndexOf(Environment.GetCommandLineArgs(),"-beaconfitprobe")>=0)
            new GameObject("Throw motion and clearance").AddComponent<RuntimeGuardFit>().throws=true;
        else if(Array.IndexOf(Environment.GetCommandLineArgs(),"-maulfitprobe")>=0)
            new GameObject("Maul motion and clearance").AddComponent<RuntimeGuardFit>().hammer=true;
    }

    private void Observe(string line,string trace,LogType type)
    {
        if(type is LogType.Exception or LogType.Assert or LogType.Error)bad++;
    }
    private IEnumerator Start()
    {
        Application.logMessageReceived+=Observe;
        Application.targetFrameRate=-1;
        startStep=Time.captureDeltaTime;
        Time.captureDeltaTime=1f/60;
        if(hammer && Array.IndexOf(Environment.GetCommandLineArgs(),"-maulskin")>=0)gloves=new RuntimeMaulSkin();
        var run=Pose();
        for(int frame=0;frame<21800 && !MissionDirector.IsGameOver && bad==0;frame++)
        {
            bool next;
            try{next=run.MoveNext();}
            catch(Exception problem){Debug.LogException(problem);break;}
            if(!next)
            {
                if(samples<60 || epoch<10 || geometry.Count<4)break;
                gloves?.Dispose();
                gloves=null;
                Debug.Log($"{Label}_PASS poses={epoch} samples={samples} geometry={geometry.Count} errors={bad}");
                Application.Quit(0);
                yield break;
            }
            yield return null;
        }
        Debug.LogError($"{Label}_FAIL pose={epoch} errors={bad}");
        Application.Quit(1);
    }

    private void OnDisable()
    {
        gloves?.Dispose();
        gloves=null;
        Application.logMessageReceived-=Observe;
        Time.captureDeltaTime=startStep;
        if(pilot)pilot.ProbeInput=null;
    }

    private static Transform Box(string name,Vector3 position,Vector3 size)
    {
        var body=new GameObject(name){layer=RuntimeNavMeshBuilder.GeometryLayer};
        body.transform.position=Origin+position;
        body.AddComponent<BoxCollider>().size=size;
        return body.transform;
    }

    private IEnumerator Pose()
    {
        while(!PlayerController.Instance || !PlayerController.Instance.Kit)yield return null;
        pilot=PlayerController.Instance;
        pilot.ProbeInput=()=>new OperatorInput(Vector2.zero,Vector2.zero,inputs);
        pilot.SetProbeProtection(throws || hammer?400:180);
        foreach(var unit in PatrolFixtures.All())
        {
            unit.enabled=false;
            unit.GetComponent<NavMeshMovementAgent>().enabled=false;
        }
        Box("Bench",Vector3.down*.18f,new Vector3(26,.36f,26));
        wall=Box("Cover",Vector3.zero,new Vector3(9,3.8f,.08f));
        wall.gameObject.SetActive(false);
        pilot.ReturnToFloor(Origin+Vector3.up*.01f,0,0);
        var kit=pilot.Kit;
        var gun=pilot.Weapon;
        var controls=new[]{OperatorAction.Primary,OperatorAction.Secondary,OperatorAction.Magnetic};
        for(int gear=0;gear<(throws?3:1);gear++)
        foreach(int slot in new[]{0,1,2})
        {
            int[] angles=slot==0?new[]{0,-85,-62,-43,-22,0,23,47,62,79,85,0,0,0,0,-32,35,0,83,-83,0,11,31,0}:
                new[]{0,-68,0,65,0,0,0,-82,45};
            for(int i=0;i<angles.Length;i++)
            {
                bool outside=i!=0;
                bool tight=slot==0?i>=13 && i<=16 || i>=20 && i<=22:i==5;
                bool left=slot==0?i>=17 && i<=19:i>=6;
                wall.gameObject.SetActive(tight);
                wall.position=Origin+new Vector3(0,1.89f,i==13?.61f:i>=20?.406f:.468f);
                pilot.ReturnToFloor(Origin+Vector3.up*.015f,0,angles[i]);
                Physics.SyncTransforms();
                if(throws && (int)kit.Selected!=gear)
                {
                    inputs=OperatorAction.CycleGear;
                    yield return null;
                    inputs=0;
                    yield return null;
                    if((int)kit.Selected!=gear)throw new InvalidOperationException("Cycle refused");
                }
                inputs=controls[slot];
                if(OperatorCamera.Requested!=outside)inputs|=OperatorAction.ToggleView;
                yield return null;
                var brace=slot==0 && i==11?OperatorAction.Crouch:slot==0 && i==12?OperatorAction.LeanRight:0;
                inputs=brace;
                if(outside && OperatorCamera.LeftShoulder!=left)
                {
                    inputs|=OperatorAction.SwapShoulder;
                    yield return null;
                    inputs=brace;
                }
                float settle=Time.time+.45f;
                while(Time.time<settle || kit.Busy || kit.Guard.ReadyIn(Time.time)>0 || gun.Drawing)yield return null;
                if(gun.CurrentSlot!=slot)throw new InvalidOperationException("Wrong receiver");
                epoch++;
                if(hammer)
                {
                    var d8=kit.Maul;
                    inputs=brace|OperatorAction.Maul;
                    yield return null;
                    if(!d8.InHand)throw new InvalidOperationException("Missed hammer selection");
                    inputs=brace;
                    int frame=0;
                    steady=false;
                    record=true;
                    while(d8.State==D8Action.Step.Draw)yield return null;
                    steady=true;
                    yield return null;
                    steady=false;
                    inputs=brace|OperatorAction.Fire;
                    int first=d8.Sweeps;
                    while(d8.Sweeps-first<2)
                    {
                        record=frame++%2==0 || Mathf.Abs(d8.Age-d8.ContactTime)<.038f;
                        yield return null;
                    }
                    inputs=brace;
                    while(d8.Moving){record=frame++%3==0;yield return null;}
                    inputs=brace|OperatorAction.Aim;
                    while(d8.Charge<1){record=frame++%4==0;yield return null;}
                    record=steady=true;
                    yield return null;
                    inputs=brace;
                    steady=false;
                    while(d8.Restricts)
                    {
                        record=frame++%3==0 || d8.Age<=.34f;
                        yield return null;
                    }
                    inputs=brace|OperatorAction.Inspect;
                    yield return null;
                    inputs=brace;
                    if(!d8.Inspecting)throw new InvalidOperationException("Missing D8 inspection");
                    while(d8.Inspecting){record=frame++%5==0;yield return null;}
                    record=true;
                    inputs=brace|OperatorAction.Maul;
                    yield return null;
                    inputs=brace;
                    while(d8.InHand)yield return null;
                    record=false;
                    inputs=0;
                    yield return null;
                    continue;
                }
                if(throws)
                {
                    kit.Refill();
                    int before=kit.Thrown;
                    inputs=brace|OperatorAction.ThrowHeld|OperatorAction.Throw;
                    yield return null;
                    for(int step=0;step<31;step++)
                    {
                        inputs=step<19?brace|OperatorAction.ThrowHeld:brace;
                        steady=step==17;
                        record=step<12 || steady || step>18;
                        yield return null;
                    }
                    record=false;
                    while(kit.Busy)yield return null;
                    if(kit.Thrown!=before+1)throw new InvalidOperationException("Missed launch");
                    inputs=0;
                    yield return null;
                    continue;
                }
                inputs|=OperatorAction.Guard;
                yield return null;
                if(!kit.Guarding)throw new InvalidOperationException("Guard edge lost");
                for(int step=0;step<49;step++)
                {
                    steady=step==24;
                    if(step==10 && (i%3==2 || i==0 || i==18))
                    {
                        if(!kit.Guard.Catch(Time.time,Vector3.forward,Vector3.back,26))
                            throw new InvalidOperationException("Expected charged animation");
                    }
                    record=steady || step<=14 || step>=26;
                    if(step==26)inputs=brace;
                    yield return null;
                }
                record=false;
                inputs=0;
                yield return null;
            }
        }
    }

    [Serializable]
    private sealed class Piece
    {
        public int key;
        public string name;
        public Vector3 centre,extent;
    }
    [Serializable]
    private struct Relative
    {
        public int key;
        public Matrix4x4 matrix;
    }
    [Serializable]
    private sealed class Measurement
    {
        public int epoch,slot,gear,motion;
        public float spin;
        public float gap,bearing;
        public bool outside,steady,left;
        public float pitch,age,lift,extension,barrier;
        public Matrix4x4 world;
        public Vector3 eye,forward;
        public Vector3 rightFore;
        public List<Relative> relative=new List<Relative>();
    }

    private void LateUpdate()
    {
        if(!record || !pilot)return;
        if(hammer?!pilot.Kit.CarryingMaul:throws?pilot.Kit.Action!=TacticalAction.Throw:!pilot.Kit.Guarding)return;
        var gun=pilot.Weapon;
        var model=gun.Gestures.Prop;
        if(!model || !model.gameObject.activeInHierarchy)return;
        var camera=OperatorCamera.Display(pilot);
        var inverse=model.worldToLocalMatrix;
        var guard=pilot.Kit.Guard;
        var kit=pilot.Kit;
        float delta=0,angle=0;
        if(throws)
        {
            var logical=TacticalKit.HandPoint(pilot,OperatorCamera.SightRay(pilot,32f));
            delta=Vector3.Distance(model.position,kit.ReleasePosition(logical));
            angle=Quaternion.Angle(model.rotation,PodMotion.Release(pilot.PlayerCamera.transform.rotation));
            if(steady && !kit.Primed)throw new InvalidOperationException("Unprimed measurement");
        }
        if(hammer)
        {
            var wrist=OperatorCamera.Socket(gun.PresentedRig.RightHand);
            delta=Vector3.Distance(model.InverseTransformPoint(wrist.position),-(D8Motion.Cant*D8Motion.Palm));
        }
        var data=new Measurement {
            gear=(int)kit.Selected,gap=delta,bearing=angle,
            epoch=epoch,slot=gun.CurrentSlot,left=OperatorCamera.LeftShoulder,outside=OperatorCamera.IsThirdPerson,steady=steady,
            pitch=pilot.Pitch,age=pilot.Kit.Age,lift=throws?1:guard.Lift(Time.time),extension=throws?0:guard.Extension(Time.time),
            barrier=wall.gameObject.activeSelf?wall.position.z-Origin.z-.04f:0,
            world=Matrix4x4.Translate(-Origin)*model.localToWorldMatrix,
            eye=model.InverseTransformPoint(camera.transform.position),
            forward=model.InverseTransformDirection(camera.transform.forward)};
        if(hammer)
        {
            data.motion=(int)kit.Maul.State;
            data.lift=kit.Maul.RaiseWeight;
            data.extension=kit.Maul.Recoil;
            data.spin=kit.Maul.Rotor;
            data.rightFore=model.InverseTransformPoint(OperatorCamera.Socket(gun.PresentedRig.RightForearm).position);
            data.age=kit.Maul.Age;
        }
        int layer=data.outside?OperatorBody.Layer:PrismRig.Layer;
        gloves?.Capture(pilot,layer,inverse,samples);
        pilot.GetComponentsInChildren(false,pieces);
        foreach(var item in pieces)
        {
            if(item.gameObject.layer!=layer || item.transform.IsChildOf(model) || !item.sharedMesh ||
               !item.TryGetComponent(out Renderer r) || !r.enabled || r.forceRenderingOff)continue;
            if(item.sharedMesh.name=="F17 contact patches")continue; // A projected foot shadow.
            var box=r.bounds;
            var centre=inverse.MultiplyPoint3x4(box.center);
            var near=Vector3.Max(Vector3.zero,new Vector3(Mathf.Abs(centre.x)-.25f,Mathf.Abs(centre.y)-.29f,Mathf.Abs(centre.z)-.135f));
            if(near.sqrMagnitude>box.extents.sqrMagnitude)continue;
            if(!geometry.TryGetValue(item.sharedMesh,out int key))
            {
                key=geometry.Count;
                geometry.Add(item.sharedMesh,key);
                var g=new Piece{key=key,name=item.sharedMesh.name,centre=item.sharedMesh.bounds.center,extent=item.sharedMesh.bounds.extents};
                Debug.Log(Label+"_MESH "+JsonUtility.ToJson(g));
            }
            data.relative.Add(new Relative{key=key,matrix=inverse*item.transform.localToWorldMatrix});
        }
        samples++;
        Debug.Log(Label+"_FRAME "+JsonUtility.ToJson(data));
    }
}
#endif

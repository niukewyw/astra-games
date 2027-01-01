using NUnit.Framework;
using UnityEngine;

public sealed class BeaconDeliveryTests
{
    private static readonly Vector3 Centre=new Vector3(-68,211,460);
    private GameObject root;

    [TearDown]
    public void Clean()
    {
        if(root)Object.DestroyImmediate(root);
    }

    private BoxCollider Panel(Vector3 centre,Vector3 span)
    {
        if(!root)root=new GameObject("Contact lane");
        var node=new GameObject("Divider"){layer=RuntimeNavMeshBuilder.GeometryLayer};
        node.transform.SetParent(root.transform,false);
        node.transform.position=Centre+centre;
        var panel=node.AddComponent<BoxCollider>();
        panel.size=span;
        Physics.SyncTransforms();
        return panel;
    }

    [TestCase(PodMode.Pulse)]
    [TestCase(PodMode.Arc)]
    [TestCase(PodMode.Decoy)]
    public void AirborneTimeoutMatchesFixedStepSolution(PodMode mode)
    {
        var initial=PodFlight.InitialSpeed(Vector3.forward,Vector3.right*3f);
        var flight=new PodFlight(mode,Centre,initial);
        for(int i=0;i<PodFlight.Steps;i++)
        {
            Assert.That(flight.Deployed || flight.Resting,Is.False);
            flight.Step();
        }
        Assert.That(flight.Deployed && !flight.Resting);
        Assert.That(flight.Elapsed,Is.EqualTo(1.30f).Within(.00001f));
        // Semi-implicit gravity sums tick numbers 1..117.
        float t=TacticalPod.Fuse;
        var impact=Centre+initial*t-Vector3.up*(8*t*(t+PodFlight.StepTime));
        Assert.That(Vector3.Distance(flight.Position,impact),Is.LessThan(.003f));
        var pt=flight.Position;
        flight.Step();
        Assert.That(flight.Position,Is.EqualTo(pt));
        Assert.That(flight.Ticks,Is.EqualTo(117));
    }

    [TestCase(PodMode.Pulse)]
    [TestCase(PodMode.Arc)]
    [TestCase(PodMode.Decoy)]
    public void ReadingTheGuideCannotAdvanceLiveFlightOrRaiseNoise(PodMode mode)
    {
        var wall=Panel(Vector3.forward*1.35f,new Vector3(42,12,.014f));
        Panel(Vector3.down*1.55f,new Vector3(42,.15f,42));
        var state=new PodFlight(mode,Centre,PodFlight.InitialSpeed(Vector3.forward,Vector3.zero));
        var sight=new PodPrediction();
        int calls=0;
        void Observe(NoiseEvent n)=>calls++;
        NoiseSystem.Emitted+=Observe;
        try
        {
            sight.Trace(state,Centre);
            Assert.That(state.Position,Is.EqualTo(Centre));
            Assert.That(state.Ticks,Is.Zero);
            Assert.That(sight.Path[0],Is.EqualTo(Centre));
            Assert.That(sight.Count,Is.InRange(3,PodFlight.Steps+1));
            Assert.That(sight.End.Deployed);
            Assert.That(sight.Path[sight.Count-1],Is.EqualTo(sight.End.Position));
            if(mode==PodMode.Pulse)
            {
                Assert.That(sight.End.Bounces,Is.InRange(2,PodFlight.MaxBounces));
                Assert.That(sight.Turns[0].z-Centre.z,Is.InRange(1.24f,1.26f));
                Assert.That(Vector3.Dot(sight.Normals[0],Vector3.back),Is.GreaterThan(.999f));
            }
            else
            {
                Assert.That(sight.End.Bounces,Is.Zero);
                Assert.That(sight.End.LastHit.collider,Is.SameAs(wall));
                Assert.That(sight.End.Position.z-Centre.z,Is.InRange(1.24f,1.26f));
                Assert.That(sight.State,Is.EqualTo(PodPrediction.Advice.Ready));
            }
            var buffer=sight.Path;
            sight.Block();
            Assert.That(sight.Count,Is.Zero);
            Assert.That(sight.State,Is.EqualTo(PodPrediction.Advice.Blocked));
            sight.Hide();
            Assert.That(sight.State,Is.EqualTo(PodPrediction.Advice.Off));
            sight.Trace(state,Centre);
            Assert.That(sight.Path,Is.SameAs(buffer));
        }
        finally {NoiseSystem.Emitted-=Observe;}
        Assert.That(calls,Is.Zero);
    }

    [Test]
    public void StoppedGrenadeKeepsItsFuseAndWarningRespectsCover()
    {
        var flight=new PodFlight(PodMode.Pulse,Centre,Vector3.up);
        flight.Enclosed();
        var sight=new PodPrediction();
        sight.Trace(flight,Centre+Vector3.right*2f);
        Assert.That(sight.State,Is.EqualTo(PodPrediction.Advice.Close));
        Assert.That(sight.End.Ticks,Is.EqualTo(PodFlight.Steps));
        Assert.That(sight.End.Position,Is.EqualTo(Centre));
        Assert.That(sight.Count,Is.EqualTo(1));
        sight.Trace(flight,Centre+Vector3.right*5f);
        Assert.That(sight.State,Is.EqualTo(PodPrediction.Advice.Ready));
        var wall=Panel(Vector3.right,new Vector3(.07f,4,4));
        sight.Trace(flight,Centre+Vector3.right*2f);
        Assert.That(sight.State,Is.EqualTo(PodPrediction.Advice.Ready));
        wall.isTrigger=true;
        Physics.SyncTransforms();
        sight.Trace(flight,Centre+Vector3.right*2f);
        Assert.That(sight.State,Is.EqualTo(PodPrediction.Advice.Close));
    }

    [Test]
    public void ReboundsStayWithinNarrowLaneAndStopOnTheFloor()
    {
        Panel(Vector3.down*1.12f,new Vector3(32,.08f,32));
        Panel(Vector3.forward*.211f,new Vector3(16,8,.04f));
        Panel(Vector3.back*.211f,new Vector3(16,8,.04f));
        var state=new PodFlight(PodMode.Pulse,Centre,Vector3.forward*34);
        var trace=new PodPrediction();
        trace.Trace(state,Centre);
        Assert.That(trace.End.Resting);
        Assert.That(trace.End.Bounces,Is.InRange(3,7));
        Assert.That(trace.Count,Is.LessThanOrEqualTo(118));
        for(int i=0;i<trace.Count;i++)
            Assert.That(Mathf.Abs(trace.Path[i].z-Centre.z),Is.LessThan(.103f));
    }

    [Test]
    public void RotorNeverUsesBallisticLogic()
    {
        Assert.Throws<System.ArgumentOutOfRangeException>(()=>new PodFlight(PodMode.Rotor,Centre,Vector3.zero));
        Assert.Throws<System.ArgumentOutOfRangeException>(()=>TacticalPod.Limit(PodMode.Rotor));
        Assert.That(PodMotion.Seats.Length,Is.EqualTo((int)PodMode.Rotor));
        Assert.That((OperatorAction.ThrowHeld & OperatorAction.Throw),Is.EqualTo(OperatorAction.None));
    }

    [TestCase(0,1,0)]
    [TestCase(0,-1,0)]
    [TestCase(1,0,0)]
    [TestCase(0,0,-1)]
    [TestCase(4,5,-2)]
    public void DeploymentFacesTheThrowerAndSitsOnItsNormal(int x,int y,int z)
    {
        var normal=new Vector3(x,y,z).normalized;
        foreach(var origin in new[]{Vector3.zero,normal,-normal,new Vector3(-.4f,.72f,.51f)})
        {
            var facing=TacticalPod.Facing(normal,origin);
            Assert.That(Vector3.Dot(facing*Vector3.up,normal),Is.GreaterThan(.9999f));
            var direction=Vector3.ProjectOnPlane(origin,normal);
            if(direction.sqrMagnitude>.0001f)
                Assert.That(Vector3.Dot(facing*Vector3.forward,direction.normalized),Is.GreaterThan(.999f));
        }
    }

    [TestCase(false,false)]
    [TestCase(false,true)]
    [TestCase(true,false)]
    [TestCase(true,true)]
    public void ReleaseMeetsTheBallisticPointWithoutRegripping(bool outside,bool reduced)
    {
        var centre=new Vector3(.13f,-.077f,.31f);
        foreach(float pitch in new[]{-86,-54,0,32,61,85})
        {
            var eye=new Pose(Centre,Quaternion.Euler(pitch,135f,0));
            var toss=eye.position+eye.rotation*centre;
            var ready=PodMotion.Lift(PodMotion.Hold,false,reduced,outside,eye,toss);
            Assert.That(ready.Visible && ready.Weight==1 && ready.Open==0);
            var last=PodMotion.Lift(.317f,false,reduced,outside,eye,toss);
            Assert.That(last.Visible && last.Weight==1 && last.Open==0);
            Assert.That(last.Grip,Is.EqualTo(toss));
            Assert.That(Quaternion.Angle(last.Rotation,PodMotion.Release(eye.rotation)),Is.LessThan(.09f));
            foreach(var mount in PodMotion.Seats)
            {
                Assert.That(mount.Curl.Length,Is.EqualTo(15));
                var rotation=last.Rotation*Quaternion.Inverse(mount.Cant);
                var hand=last.Grip-rotation*mount.Palm;
                Assert.That(Vector3.Distance(hand+rotation*mount.Palm,toss),Is.LessThan(.0001f));
            }
            var away=PodMotion.Lift(.38f,true,reduced,outside,eye,toss);
            Assert.That(!away.Visible && away.Open>.91f);
            var done=PodMotion.Lift(TacticalKit.PodDuration,true,reduced,outside,eye,toss);
            Assert.That(!done.Visible && done.Open==0 && done.Weight==0);
        }
    }

    [TestCase(PodMode.Arc,4,false)]
    [TestCase(PodMode.Arc,4,true)]
    [TestCase(PodMode.Decoy,5,false)]
    [TestCase(PodMode.Decoy,5,true)]
    public void EveryPulseConsumesOneWindowAndRetractsBeforeRemoval(PodMode mode,int reserve,bool quiet)
    {
        root=Object.Instantiate(Resources.Load<GameObject>("Station/"+TacticalSignals.Model(mode)));
        var rig=TacticalSignals.Prepare(root.transform,mode);
        Assert.That(rig.Mode,Is.EqualTo(mode));
        Assert.That(rig.Lamps,Is.EqualTo(reserve));
        Assert.That(rig.Extension,Is.Zero);
        for(int i=0;i<reserve;i++)
        {
            float start=i*TacticalPod.FieldInterval;
            rig.Active(start+.043f,i+1,quiet);
            Assert.That(rig.Lamps,Is.EqualTo(reserve-i));
            if(quiet)Assert.That(rig.Amplitude,Is.Zero);
            else Assert.That(rig.Amplitude,Is.GreaterThan(.99f));
            rig.Active(start+.226f,i+1,quiet);
            Assert.That(rig.Lamps,Is.EqualTo(reserve-i-1));
            Assert.That(rig.Extension,Is.EqualTo(1));
        }
        rig.Active(TacticalPod.Lifetime(mode),reserve,quiet);
        Assert.That(rig.Power==0 && rig.Extension==0 && rig.Lamps==0);
        rig.Standby();
        Assert.That(rig.Power==1 && rig.Extension==0 && rig.Lamps==reserve);
    }

    [TestCase("A4Arc",29616)]
    [TestCase("A4Relay",30912)]
    [TestCase("L5Latch",14976)]
    [TestCase("L5Port",29856)]
    [TestCase("L5Starboard",31776)]
    public void DeviceSoundsFitTheDistanceMixerAndPulseSpacing(string sound,int samples)
    {
        var clip=Resources.Load<AudioClip>("Audio/"+sound);
        Assert.That(clip,Is.Not.Null);
        Assert.That(clip.samples,Is.EqualTo(samples));
        Assert.That(clip.length,Is.LessThan(TacticalPod.FieldInterval));
        Assert.That(clip.channels==1 && clip.frequency==48000);
        Assert.That(clip.loadType,Is.EqualTo(AudioClipLoadType.DecompressOnLoad));
    }
}

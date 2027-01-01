using NUnit.Framework;
using UnityEngine;

public sealed class SentinelPoseTests
{
    private GameObject owner;
    private Transform root, model;
    private CapsuleCollider body;
    private SentinelPose pose;
    private const float Dt = 1f/60f;

    private void Spawn(EnemyType type)
    {
        var resource = Resources.Load<GameObject>("Station/Sentry"+type);
        Assert.That(resource, Is.Not.Null, "Rebuild the imported sentinel prefabs.");
        owner = new GameObject("Articulation test");
        root = owner.transform;
        root.SetPositionAndRotation(new Vector3(5f,1.09f,-2f),Quaternion.Euler(0f,22f,0f));
        body = owner.AddComponent<CapsuleCollider>();
        model = Object.Instantiate(resource,root,false).transform;
        pose = owner.AddComponent<SentinelPose>();
        pose.BindForProbe(type,model);
        Assert.That(pose.Bound,Is.True);
    }

    [TearDown]
    public void DisposeActor()
    {
        if (owner) Object.DestroyImmediate(owner);
    }

    private Transform Part(string name)
    {
        foreach (var part in model.GetComponentsInChildren<Transform>(true))
            if (part.name==name) return part;
        Assert.Fail("Missing joint "+name);
        return null;
    }

    private Vector3 Target => root.TransformPoint(new Vector3(1.7f,1.4f,8f));

    private void Unchanged(System.Action step)
    {
        var nodes = root.GetComponentsInChildren<Transform>(true);
        var previous = System.Array.ConvertAll(nodes,node => new Pose(node.localPosition,node.localRotation));
        step();
        for (int i=0; i<nodes.Length; i++)
        {
            Assert.That(Vector3.Distance(nodes[i].localPosition,previous[i].position),
                Is.LessThan(.000001f),nodes[i].name);
            Assert.That(Mathf.Abs(Quaternion.Dot(nodes[i].localRotation,previous[i].rotation)),
                Is.GreaterThan(.999999f),nodes[i].name);
        }
    }

    [Test]
    public void LethalSecondShotLatchesTheLeftTubeOnceWithoutMovingAJoint()
    {
        Spawn(EnemyType.Guardian);
        pose.TickForProbe(Dt,Target,1f,fired:true);
        for(int i=0;i<50;i++)pose.TickForProbe(Dt,Target);
        Transform right=Part("MuzzleR");
        Transform left=Part("MuzzleL");
        Assert.That(pose.Muzzle,Is.SameAs(right));
        Assert.That(pose.ChargingMuzzle,Is.SameAs(left));
        float recoil=pose.Recoil;
        Unchanged(()=>pose.FreezeShot(false,true));
        Assert.That(pose.Muzzle,Is.SameAs(right));
        Unchanged(()=>pose.FreezeShot(true,false));
        Assert.That(pose.Muzzle,Is.SameAs(right));
        Unchanged(()=>pose.FreezeShot(true,true));
        Assert.That(pose.Muzzle,Is.SameAs(left));
        Unchanged(()=>pose.FreezeShot(true,true));
        Assert.That(pose.Muzzle,Is.SameAs(left));
        Assert.That(pose.Recoil,Is.EqualTo(recoil));
    }

    [TestCase(EnemyType.Scout)]
    [TestCase(EnemyType.Guardian)]
    public void SocketsReactToThreatFireAndImpactButNeverDriveGameplay(EnemyType type)
    {
        Spawn(type);
        Vector3 start = root.position;
        Quaternion facing = root.rotation;
        Vector3 eye = root.InverseTransformPoint(pose.EyeFocus.position);
        Assert.That(eye.y, Is.EqualTo(.46f).Within(.01f));
        Assert.That(eye.z, Is.GreaterThan(.35f));
        Assert.That(pose.Muzzle, Is.Not.Null);
        var look = Part(type==EnemyType.Guardian ? "Head" : "Gimbal");
        var rest = look.rotation;
        for (int i=0; i<40; i++) pose.TickForProbe(Dt,Target,1f,1f);
        Assert.That(pose.Charge,Is.GreaterThan(.98f));
        Assert.That(Quaternion.Angle(look.rotation,rest),Is.GreaterThan(6f));
        Unchanged(() => pose.TickForProbe(0f,Vector3.zero,hit:true,fired:true,dead:true));
        Assert.That(pose.Settled,Is.False);
        pose.TickForProbe(Dt,Target,1f,hit:true,fired:true);
        Assert.That(pose.Impact,Is.GreaterThan(.9f));
        Assert.That(pose.Recoil,Is.GreaterThan(.9f));
        if (type==EnemyType.Guardian) Assert.That(pose.Muzzle,Is.SameAs(Part("MuzzleR")));
        for (int i=0; i<40; i++) pose.TickForProbe(Dt,Target);
        Assert.That(Mathf.Abs(pose.Impact)+pose.Recoil+pose.Charge,Is.LessThan(.01f));
        pose.TickForProbe(Dt,Target,1f,fired:true);
        if (type==EnemyType.Guardian) Assert.That(pose.Muzzle,Is.SameAs(Part("MuzzleL")));
        Assert.That(body.enabled,Is.True);
        Assert.That(root.position,Is.EqualTo(start));
        Assert.That(root.rotation,Is.EqualTo(facing));
    }

    [TestCase(30)]
    [TestCase(60)]
    [TestCase(120)]
    public void HeavyAlternatesPlantsAndKeepsTheSoleFixedWhileMovingAndTurning(int fps)
    {
        Spawn(EnemyType.Guardian);
        Transform left = Part("SoleL"), right = Part("SoleR");
        bool swungLeft=false, swungRight=false;
        var error=0f;
        var slip=0f;
        var lift=0f;
        for (int i=0; i<fps*4; i++)
        {
            if (i<fps*2) root.position += root.forward*(2.35f/fps);
            else if (i<fps*3) root.Rotate(Vector3.up,150f/fps);
            pose.TickForProbe(1f/fps,Target);
            Assert.That(pose.LeftPlanted || pose.RightPlanted,Is.True);
            swungLeft |= !pose.LeftPlanted;
            swungRight |= !pose.RightPlanted;
            error = Mathf.Max(error,pose.LastGroundError);
            slip = Mathf.Max(slip,pose.LastFootSlide);
            lift = Mathf.Max(lift,Mathf.Max(left.position.y,right.position.y));
        }
        Assert.That(swungLeft && swungRight,Is.True);
        Assert.That(pose.LeftPlanted && pose.RightPlanted,Is.True);
        Assert.That(pose.Footfalls,Is.GreaterThanOrEqualTo(8));
        Assert.That(lift,Is.GreaterThan(.08f));
        Assert.That(error,Is.LessThan(.002f),"Floor error (m)");
        Assert.That(slip,Is.LessThan(.002f),"Planted foot slide (m)");
        root.position += new Vector3(6f,2.5f,-2f);
        pose.TickForProbe(Dt,Target);
        Assert.That(pose.LeftPlanted && pose.RightPlanted,Is.True);
        Assert.That(pose.LastGroundError,Is.LessThan(.002f));
        Assert.That(pose.LastFootSlide,Is.LessThan(.002f));
    }

    // Project both heel rows and the articulated toe's tread surface. Merely
    // testing the Sole locator misses a low pitched toe on slow pivots.
    private sealed class Tread
    {
        private readonly Transform heel, toe;
        private readonly Vector3 front, back, inner, outer, localForward;
        private Vector3 plantedFront, plantedBack;
        private bool planted;
        public float Lowest, Slip, Lag, CurrentLag, Lift;

        public Tread(SentinelPoseTests fixture,string side,int sign)
        {
            heel=fixture.Part("Ankle"+side);
            toe=fixture.Part("Toe"+side);
            Transform model=fixture.model;
            float x=.322f*sign;
            Vector3 At(float a,float z) => model.TransformPoint(new Vector3(a,-1.09f,z));
            back=heel.InverseTransformPoint(At(x,-.157f));
            front=heel.InverseTransformPoint(At(x,-.056f));
            inner=toe.InverseTransformPoint(At(x-.078f*sign,.315f));
            outer=toe.InverseTransformPoint(At(x+.078f*sign,.287f));
            localForward=heel.InverseTransformDirection(fixture.root.forward);
        }

        public void Record(bool loaded,Transform actor)
        {
            var rear=heel.TransformPoint(back);
            var sole=heel.TransformPoint(front);
            var tip=toe.TransformPoint(inner);
            var pad=toe.TransformPoint(outer);
            var floor=actor.position.y-1.09f;
            float low=Mathf.Min(Mathf.Min(sole.y,rear.y),Mathf.Min(pad.y,tip.y))-floor;
            Lowest=Mathf.Min(Lowest,low);
            Lift=Mathf.Max(Lift,low);
            if(loaded)
            {
                CurrentLag=Vector3.Angle(actor.forward,heel.TransformDirection(localForward));
                Lag=Mathf.Max(Lag,CurrentLag);
                if(planted)
                {
                    Slip=Mathf.Max(Slip,Vector3.Distance(plantedBack,rear));
                    Slip=Mathf.Max(Slip,Vector3.Distance(plantedFront,tip));
                }
                else
                {
                    plantedBack=rear;
                    plantedFront=tip;
                }
                Assert.That(Mathf.Abs(low),Is.LessThan(.001f));
            }
            planted=loaded;
        }
    }

    [TestCase(30,229.5f,0f,false)]
    [TestCase(60,-229.5f,0f,false)]
    [TestCase(120,25f,0f,false)]
    [TestCase(30,229.5f,2.35f,true)]
    [TestCase(60,-229.5f,1.7f,false)]
    [TestCase(120,150f,0f,true)]
    [TestCase(120,229.5f,2.35f,true)]
    public void HeavyKeepsInsideFootFacingTheTurnWithoutDraggingItsTread(int fps,float rate,float speed,bool reverse)
    {
        Spawn(EnemyType.Guardian);
        var port=new Tread(this,"L",-1);
        var starboard=new Tread(this,"R",1);
        for(int i=0;i<fps*3;i++)
        {
            if(i<Mathf.RoundToInt(fps*1.65f))
            {
                root.Rotate(Vector3.up,(reverse && i>fps*.82f ? -rate : rate)/fps);
                root.position+=root.forward*(speed/fps);
            }
            pose.TickForProbe(1f/fps,Target,1f,hit:i==fps);
            Assert.That(pose.LeftPlanted || pose.RightPlanted,Is.True);
            port.Record(pose.LeftPlanted,root);
            starboard.Record(pose.RightPlanted,root);
        }
        Assert.That(pose.LeftPlanted && pose.RightPlanted,Is.True);
        foreach(var foot in new[]{port,starboard})
        {
            Assert.That(foot.Lowest,Is.GreaterThan(-.00045f),"Toe penetrating deck");
            Assert.That(foot.Slip,Is.LessThan(.00125f),"Planted tread slip");
            Assert.That(foot.Lag,Is.LessThan(55f),"Inside foot left behind");
            Assert.That(foot.CurrentLag,Is.LessThan(10f),"Final heading");
            Assert.That(foot.Lift,Is.GreaterThan(.018f),"Inside foot never unloaded");
        }
    }

    [TestCase(30,  1f)]
    [TestCase(30, -1f)]
    [TestCase(60,  1f)]
    [TestCase(60, -1f)]
    [TestCase(120, 1f)]
    [TestCase(120,-1f)]
    public void CoverStepAndUnbracedReturnKeepTheLoadedTreadsOnDeck(int fps, float side)
    {
        Spawn(EnemyType.Guardian);
        var port=new Tread(this,"L",-1);
        var starboard=new Tread(this,"R",1);
        Vector3 start=root.position, lateral=root.right*side;
        float dt=1f/fps, distance=0f, speed=0f;
        float home=model.localPosition.y;
        for(int i=0;i<fps*3;i++)
        {
            // The nav agent accelerates out of a stationary hold just as
            // the chassis unbraces, reversing the lateral load on both legs.
            bool retreat=i*dt<1.3f;
            float target=retreat ? 1.29f : 0f;
            speed=distance==target ? 0f : Mathf.MoveTowards(speed,2.35f,22f*dt);
            distance=Mathf.MoveTowards(distance,target,speed*dt);
            root.position=start+lateral*distance;
            pose.TickForProbe(dt,Target,1f,bracing:retreat);
            Assert.That(pose.LeftPlanted || pose.RightPlanted,Is.True);
            port.Record(pose.LeftPlanted,root);
            starboard.Record(pose.RightPlanted,root);
            Assert.That(pose.LastGroundError,Is.LessThan(.002f));
            Assert.That(home-model.localPosition.y,Is.LessThan(.15f));
        }
        Assert.That(pose.LeftPlanted && pose.RightPlanted,Is.True);
        Assert.That(pose.Footfalls,Is.GreaterThanOrEqualTo(6));
        Assert.That(Mathf.Max(port.Slip,starboard.Slip),Is.LessThan(.00125f));
        Assert.That(model.localPosition.y,Is.EqualTo(home).Within(.004f));
    }

    [Test]
    public void ScoutKeepsBothRotorAxesFixedAndMovesItsHull()
    {
        Spawn(EnemyType.Scout);
        Transform left = Part("RotorL"), right = Part("RotorR"), hull = Part("Hull");
        var leftAxis=Part("RotorAxisL");
        var rightAxis=Part("RotorAxisR");
        var firstL = left.localRotation;
        var firstR = right.localRotation;
        var axisL = left.parent.InverseTransformPoint(leftAxis.position);
        var axisR = right.parent.InverseTransformPoint(rightAxis.position);
        var low = float.PositiveInfinity;
        var high = float.NegativeInfinity;
        for (int i=0; i<120; i++)
        {
            pose.TickForProbe(Dt,Target);
            var y = root.InverseTransformPoint(hull.position).y;
            low = Mathf.Min(low,y);
            high = Mathf.Max(high,y);
            Assert.That(Vector3.Distance(left.parent.InverseTransformPoint(leftAxis.position),axisL),
                Is.LessThan(.0002f));
            Assert.That(Vector3.Distance(right.parent.InverseTransformPoint(rightAxis.position),axisR),
                Is.LessThan(.0002f));
        }
        Assert.That(high-low,Is.GreaterThan(.05f));
        Assert.That(Quaternion.Angle(firstL,left.localRotation),Is.GreaterThan(50f));
        Assert.That(Quaternion.Angle(firstR,right.localRotation),Is.GreaterThan(50f));
    }

    [TestCase(EnemyType.Scout)]
    [TestCase(EnemyType.Guardian)]
    public void CollapseReachesStableContactFromAnActivePoseAndCanRebind(EnemyType type)
    {
        Spawn(type);
        var initial = root.InverseTransformPoint(pose.EyeFocus.position);
        for (int i=0; i<11; i++)
        {
            root.position += root.forward*.033f;
            pose.TickForProbe(Dt,Target,1f,.8f,hit:i==10);
        }
        var lastPosition = root.position;
        for (int i=0; i<90; i++) pose.TickForProbe(Dt,Target,dead:true,deathElapsed:i*Dt);
        Assert.That(pose.Settled,Is.True);
        Assert.That(model.localPosition.y,Is.LessThan(-.24f));
        Assert.That(pose.LastGroundError,Is.LessThan(.002f));
        Assert.That(body.enabled,Is.True,"Collision belongs to gameplay, independently from animation.");
        Assert.That(root.position,Is.EqualTo(lastPosition));
        Unchanged(() => pose.TickForProbe(.3f,Target,1f,1f,true,true,true,2f));
        pose.BindForProbe(type,model);
        Assert.That(pose.Settled,Is.False);
        Assert.That(Vector3.Distance(root.InverseTransformPoint(pose.EyeFocus.position),initial),
            Is.LessThan(.0001f));
    }
}

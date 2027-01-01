using NUnit.Framework;
using UnityEngine;

public sealed class DroneRoleTests
{
    private static readonly Vector3 Site=new Vector3(185f,213f,105f);
    private GameObject fixture;
    [SetUp] public void SetUp() => fixture=new GameObject("Drone role lane");
    [TearDown] public void Clean() => Object.DestroyImmediate(fixture);

    private GameObject Piece(Vector3 at,int layer=0)
    {
        var item=new GameObject("Lane fitting"){layer=layer};
        item.transform.SetParent(fixture.transform,false);
        item.transform.position=Site+at;
        return item;
    }
    private BoxCollider Wall(Vector3 at,Vector3 size)
    {
        var body=Piece(at,RuntimeNavMeshBuilder.GeometryLayer).AddComponent<BoxCollider>();
        body.size=size;
        Physics.SyncTransforms();
        return body;
    }
    private PlayerController Player()
    {
        var pilot=Piece(Vector3.zero,9);
        var motor=pilot.AddComponent<CharacterController>();
        motor.height=1.8f;
        motor.center=Vector3.up*.9f;
        motor.radius=.31f;
        var actor=pilot.AddComponent<PlayerController>();
        Physics.SyncTransforms();
        return actor;
    }

    [TestCase(DroneRole.Patrol,EnemyType.Scout)]
    [TestCase(DroneRole.Ram,EnemyType.Scout)]
    [TestCase(DroneRole.Mortar,EnemyType.Guardian)]
    [TestCase(DroneRole.Mender,EnemyType.Scout)]
    public void ArchetypeDoesNotReassignSquadDutyOrChangeDeploymentHealth(DroneRole role,EnemyType frame)
    {
        var pilot=Player();
        var unit=Piece(Vector3.forward*6f);
        unit.AddComponent<SteeringMovementAgent>();
        unit.AddComponent<CapsuleCollider>();
        var actor=unit.AddComponent<EnemyAI>();
        actor.enabled=false;
        var tuning=SentinelTuning.For(frame);
        tuning.Health+=11f;
        actor.Initialize(frame,pilot,null,tuning);
        actor.SetRole(role);
        actor.SetRole(role);
        Assert.That(actor.Archetype,Is.EqualTo(role));
        Assert.That(actor.MaxHealth,Is.EqualTo(tuning.Health));
        Assert.That(actor.CurrentHealth,Is.EqualTo(tuning.Health));
        Assert.That(actor.Role,Is.EqualTo(SentinelRole.Independent));
        Assert.That(actor.RoleLabel,Is.Not.Empty);
        Assert.That(actor.SkillWarning,Is.Empty);
        Assert.That(actor.GroundDanger,Is.False);
        Assert.That(actor.IsWindingUp,Is.False);
        Assert.That(actor.SkillProgress,Is.Zero);
        Assert.That(unit.GetComponents<DroneRig>().Length,Is.EqualTo(role==DroneRole.Patrol?0:1));
    }

    [Test]
    public void TrajectoryAndGroundWarningUseOnlyTheCommittedMark()
    {
        var pilot=Player();
        Wall(new Vector3(0,-.1f,4f),new Vector3(24,.2f,24));
        var source=Site+new Vector3(0,2.27f,8f);
        Assert.That(DroneArc.Plan(source,Site+Vector3.up*1.62f,null,out var arc),Is.True);
        Assert.That(arc.At(-1f),Is.EqualTo(source));
        Assert.That(arc.At(arc.Seconds+1f),Is.EqualTo(arc.End));
        Assert.That(arc.At(arc.Seconds*.5f).y,Is.GreaterThan(source.y));
        Assert.That(arc.Seconds,Is.GreaterThan(1f));
        Assert.That(arc.Threatens(pilot),Is.True);
        var fixedPoint=arc.End;
        pilot.transform.position+=Vector3.right*3f;
        Physics.SyncTransforms();
        Assert.That(arc.Threatens(pilot),Is.False);
        Assert.That(arc.End,Is.EqualTo(fixedPoint));
    }

    [Test]
    public void NoFloorOrAnInterveningRoofPreventsAFalseLandingMarker()
    {
        var source=Site+new Vector3(0,2.27f,8f);
        var mark=Site+Vector3.up*1.62f;
        Assert.That(DroneArc.Plan(source,mark,null,out _),Is.False);
        Wall(new Vector3(0,-.1f,4f),new Vector3(24,.2f,24));
        var roof=Wall(new Vector3(0,2.68f,4f),new Vector3(24,.05f,24));
        Assert.That(DroneArc.Plan(source,mark,null,out _),Is.False);
        roof.isTrigger=true;
        Physics.SyncTransforms();
        Assert.That(DroneArc.Plan(source,mark,null,out _),Is.True);
    }

    [Test]
    public void ClosingCoverStopsAHighSpeedSegmentOnTheNearSide()
    {
        var from=Site+new Vector3(0,1f,4f);
        var to=Site+new Vector3(0,1f,0f);
        Assert.That(DroneArc.Obstruction(from,to,null,out _),Is.False);
        var wall=Wall(new Vector3(0,1f,2f),new Vector3(6,3,.02f));
        Assert.That(DroneArc.Obstruction(from,to,null,out var impact),Is.True);
        Assert.That(impact.z,Is.GreaterThan(wall.bounds.max.z+DroneArc.Pellet-.001f));
        Assert.That(DroneArc.Obstruction(wall.bounds.center,to,null,out _),Is.True);
    }

    [Test]
    public void SplashHonorsSeparatePlayerAndCoverLayers()
    {
        var pilot=Player();
        var pulse=Site+new Vector3(0,.12f,1.6f);
        Assert.That(DroneArc.Exposed(pulse,pilot,out var gap),Is.True);
        Assert.That(gap,Is.LessThan(DroneArc.Radius));
        var plate=Wall(new Vector3(0,1f,.85f),new Vector3(4,2,.04f));
        Assert.That(DroneArc.Exposed(pulse,pilot,out _),Is.False);
        Assert.That(DroneArc.Exposed(plate.bounds.center,pilot,out _),Is.False);
        plate.isTrigger=true;
        Physics.SyncTransforms();
        Assert.That(DroneArc.Exposed(pulse,pilot,out _),Is.True);
    }
}

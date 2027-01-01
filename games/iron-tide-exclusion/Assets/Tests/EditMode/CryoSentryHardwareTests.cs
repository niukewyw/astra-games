using NUnit.Framework;
using UnityEngine;

// Use a static player capsule, layer-8 solid cover, ShotTrace and mission
// receipts in an isolated lane. No renderer or input emulation is required.
public sealed class CryoSentryHardwareTests
{
    private static readonly Vector3 Floor = new Vector3(461f, 0, 17f);
    private GameObject stage, gate;
    private MissionDirector owner;
    private PlayerController pilot;
    private CryoSentry sentry;
    private CryoSentryTestHead rig;
    private bool entryReady;

    private GameObject Item(string id)
    {
        var item = new GameObject(id);
        item.transform.SetParent(stage.transform, false);
        return item;
    }

    private CryoSentry Mount(string id)
    {
        var unit = Item(id);
        unit.transform.SetPositionAndRotation(Floor + new Vector3(0, 4.85f, 8), Quaternion.Euler(0, 180, 0));
        new GameObject("Model").transform.SetParent(unit.transform, false);
        rig = new CryoSentryTestHead();
        var result = unit.AddComponent<CryoSentry>();
        result.EntryReady = () => entryReady;
        result.BindHead(owner, id, Vector3.back, 4.85f, rig);
        return result;
    }

    [SetUp]
    public void SetUp()
    {
        stage = new GameObject("R04 isolated test lane");
        var station = Item("Navigation fixture");
        station.SetActive(false);
        var deck = station.AddComponent<HeliosStation>();
        gate = Item("Gate");
        gate.SetActive(false);
        deck.Configure(gate, new Transform[0], null, new Transform[0]);
        owner = Item("Mission").AddComponent<MissionDirector>();
        owner.RegisterRouteGate(deck);
        var player = Item("Pilot");
        player.layer = 9;
        player.transform.position = Floor;
        // The CharacterController only creates its moving native query shape in Play Mode.
        // Keep the controller for player wiring and expose its authored capsule in Edit Mode.
        var controller = player.AddComponent<CharacterController>();
        controller.enabled = false;
        var capsule = player.AddComponent<CapsuleCollider>();
        capsule.height = 1.8f;
        capsule.radius = .34f;
        capsule.center = Vector3.up * .9f;
        pilot = player.AddComponent<PlayerController>();
        var eye = Item("Pilot view").AddComponent<Camera>();
        eye.transform.SetParent(player.transform, false);
        eye.transform.localPosition = Vector3.up * 1.62f;
        pilot.Initialize(eye);
        pilot.ClearDeploymentProtectionForTest();
        entryReady = true;
        sentry = Mount("R04_A");
        Physics.SyncTransforms();
    }

    [TearDown]
    public void TearDown()
    {
        if (stage) Object.DestroyImmediate(stage);
        Physics.SyncTransforms();
    }

    private void Step(int frames)
    {
        for (int f = 0; f < frames; ++f) sentry.Advance(.01f);
    }

    private void Lock()
    {
        for (int f = 0; f < 450 && !sentry.Locked; ++f) sentry.Advance(.01f);
        Assert.That(sentry.Locked && sentry.HasLineOfSight, Is.True,
            $"gate={sentry.Vulnerable} eye={CryoSentry.FirstIsPilot(rig.EyeFocus.position, pilot.PlayerCamera.transform.position, pilot)} " +
            $"progress={sentry.Detection01} warning={sentry.WarningSequence} shot={sentry.ShotCount}");
        Assert.That(sentry.ShotCount, Is.Zero);
        Assert.That(sentry.Remaining, Is.InRange(.26f, .281f));
    }

    private BoxCollider Cover(Vector3 at, Vector3 size)
    {
        var wall = Item("Solid shield");
        wall.transform.position = at;
        wall.layer = RuntimeNavMeshBuilder.GeometryLayer;
        var volume = wall.AddComponent<BoxCollider>();
        volume.size = size;
        Physics.SyncTransforms();
        return volume;
    }

    private CryoSentryTarget AimAt(Vector3 aim, out DamageInfo damage)
    {
        var ray = new Ray(pilot.PlayerCamera.transform.position, aim - pilot.PlayerCamera.transform.position);
        Assert.That(ShotTrace.Cast(ray, 30, out var hit), Is.True);
        damage = new DamageInfo(34f, hit.point, ray.direction, pilot.gameObject);
        return hit.collider.GetComponentInParent<CryoSentryTarget>();
    }

    [TestCase(false)]
    [TestCase(true)]
    public void SameLockHitsAStationaryPilotAndMissesALateSidestep(bool sidestep)
    {
        int warnings = 0, fired = 0;
        sentry.Charging += _ => ++warnings;
        sentry.Fired += _ => ++fired;
        Lock();
        Vector3 frozen = sentry.AimPoint;
        if (sidestep)
        {
            pilot.transform.position += Vector3.right * .93f;
            Physics.SyncTransforms();
        }
        for (int i = 0; i < 36 && fired == 0; ++i)
        {
            sentry.Advance(.01f);
            Assert.That(sentry.AimPoint, Is.EqualTo(frozen));
        }
        Assert.That(warnings, Is.EqualTo(1));
        Assert.That(fired, Is.EqualTo(1));
        Assert.That(sentry.ShotCount, Is.EqualTo(1));
        Assert.That(rig.Flashes, Is.EqualTo(1));
        Assert.That(sentry.LastShotHit, Is.EqualTo(!sidestep));
        Assert.That(sentry.LastShotPaid, Is.EqualTo(!sidestep));
        Assert.That(pilot.CurrentHealth < 100, Is.EqualTo(!sidestep));
        Assert.That(sentry.LastShotEnd.z, Is.GreaterThanOrEqualTo(13.599f));
    }

    [TestCase("interior")]
    [TestCase("north")]
    [TestCase("threshold")]
    public void ClosedAccessRevokesAcquisitionWarningDamageAndPulse(string reason)
    {
        Lock();
        if (reason == "interior") entryReady = false;
        if (reason == "north") gate.SetActive(true);
        if (reason == "threshold") pilot.transform.position = new Vector3(Floor.x, 0, 13.59f);
        Physics.SyncTransforms();
        Step(360);
        Assert.That(sentry.ShotCount, Is.Zero);
        Assert.That(sentry.IsCharging || sentry.HasLineOfSight || sentry.Alerted || sentry.Vulnerable, Is.False);
        Assert.That(sentry.Pulse(pilot.transform.position, Floor), Is.False);
        Assert.That(sentry.ApplyDamage(new DamageInfo(1000, rig.Head.position, Vector3.forward, pilot.gameObject)), Is.False);
        Assert.That(sentry.Health, Is.EqualTo(sentry.MaxHealth));
    }

    [TestCase("closed", false, false)]
    [TestCase("wall", false, false)]
    [TestCase("plate", true, false)]
    [TestCase("capacitor", true, true)]
    public void MagneticRoundStopsOnR04WithoutChargingASecondTarget(string kind,bool paid,bool kill)
    {
        var eye=pilot.PlayerCamera.transform.position;
        var aim=kind=="plate"?rig.Head.position:sentry.WeakLeft;
        var ray=new Ray(eye,aim-eye);
        var rear=Item("Behind R04");
        rear.transform.position=ray.GetPoint(12f);
        rear.AddComponent<CapsuleCollider>();
        rear.AddComponent<SteeringMovementAgent>();
        var guard=rear.AddComponent<EnemyAI>();
        guard.enabled=false;
        guard.Initialize(EnemyType.Guardian,pilot,null,SentinelTuning.EliteGuardian());
        if(kind=="closed")entryReady=false;
        if(kind=="wall")Cover(Floor+new Vector3(0,2.5f,4),new Vector3(2.5f,5f,.18f));
        Physics.SyncTransforms();
        int received=M6Discharge.Fire(pilot,ray,null,20f,1f,out bool down);
        Assert.That(received,Is.EqualTo(paid?1:0));
        Assert.That(down,Is.EqualTo(kill));
        Assert.That(owner.Cleared(sentry.Id),Is.EqualTo(kill));
        Assert.That(sentry.Health,Is.EqualTo(kill?0f:paid?100f-162f*.55f:100f).Within(.01f));
        Assert.That(guard.CurrentHealth,Is.EqualTo(guard.MaxHealth));
    }

    [Test]
    public void RealWallStopsOpticsInterferenceAndPlayerFire()
    {
        Lock();
        Cover(Floor + new Vector3(0, 2.5f, 4), new Vector3(2.5f, 5f, .18f));
        Assert.That(AimAt(sentry.WeakLeft, out _), Is.Null);
        Assert.That(sentry.Pulse(Floor, Floor + Vector3.forward), Is.False);
        Step(1);
        Assert.That(sentry.IsCharging || sentry.HasLineOfSight, Is.False);
        Assert.That(sentry.Alerted, Is.True);
        Step(240);
        Assert.That(sentry.ShotCount, Is.Zero);
        Assert.That(sentry.Alerted, Is.False);
        Assert.That(pilot.CurrentHealth, Is.EqualTo(100f));
    }

    [Test]
    public void EmbeddedOpticalOriginAndBlockedMuzzleCannotShoot()
    {
        Lock();
        var point = pilot.PlayerCamera.transform.position;
        Assert.That(CryoSentry.FirstIsPilot(rig.EyeFocus.position, point, pilot), Is.True);
        var wall = Cover(rig.Muzzle.position, Vector3.one * .10f);
        Assert.That(CryoSentry.FirstIsPilot(rig.Muzzle.position, point, pilot), Is.False);
        Assert.That(CryoSentry.FirstIsPilot(rig.EyeFocus.position, point, pilot), Is.True);
        Step(1);
        Assert.That(sentry.IsCharging, Is.False);
        wall.transform.position = rig.EyeFocus.position;
        Physics.SyncTransforms();
        Assert.That(CryoSentry.FirstIsPilot(rig.EyeFocus.position, point, pilot), Is.False);
        Step(50);
        Assert.That(sentry.ShotCount, Is.Zero);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void PowerCutSilencesLiveAndNewUnitsWithoutAwardingKills(bool alreadyJammed)
    {
        Lock();
        if (alreadyJammed) Assert.That(sentry.Pulse(Floor, Floor + Vector3.forward * 3), Is.True);
        owner.IsolateTurrets();
        sentry.Advance(0);
        Assert.That(sentry.PoweredDown && !sentry.Disabled, Is.True);
        Assert.That(sentry.IsCharging || sentry.Vulnerable || sentry.Jammed || sentry.Alerted, Is.False);
        Assert.That(rig.StandbyCount, Is.EqualTo(1));
        sentry.enabled = false;
        sentry.enabled = true;
        Step(500);
        Assert.That(sentry.ShotCount, Is.Zero);
        Assert.That(sentry.Health, Is.EqualTo(sentry.MaxHealth));
        Assert.That(rig.StandbyCount, Is.EqualTo(1));
        Assert.That(rig.Collapse, Is.Zero);
        foreach (var target in sentry.GetComponentsInChildren<CryoSentryTarget>(true))
            Assert.That(target.GetComponent<Collider>().enabled, Is.False);
        var restored = Mount("R04_B");
        Assert.That(restored.PoweredDown && !restored.Disabled, Is.True);
        Assert.That(rig.StandbyCount, Is.EqualTo(1));
        Assert.That(owner.DisabledEnemies, Is.Zero);
        Assert.That(owner.Cleared(sentry.Id) || owner.Cleared(restored.Id), Is.False);
    }

    [Test]
    public void LowerSampleKeepsLockButDoesNotRedirectAnAlreadyCommittedShot()
    {
        Lock();
        Vector3 frozen = sentry.AimPoint;
        Vector3 chest = pilot.transform.position + Vector3.up * 1.18f;
        Vector3 eye = rig.EyeFocus.position, muzzle = rig.Muzzle.position;
        var bar = Cover(Vector3.Lerp(muzzle, frozen, .5f), Vector3.one * .064f);
        Assert.That(CryoSentry.FirstIsPilot(eye, frozen, pilot), Is.True);
        Assert.That(CryoSentry.FirstIsPilot(muzzle, frozen, pilot), Is.False);
        Assert.That(CryoSentry.FirstIsPilot(eye, chest, pilot), Is.True);
        Assert.That(CryoSentry.FirstIsPilot(muzzle, chest, pilot), Is.True);
        Step(3);
        Assert.That(sentry.Locked, Is.True);
        Assert.That(sentry.AimPoint, Is.EqualTo(frozen));
        Step(36);
        Assert.That(sentry.ShotCount, Is.EqualTo(1));
        Assert.That(sentry.LastShotHit || sentry.LastShotPaid, Is.False);
        Assert.That(Vector3.Distance(bar.ClosestPoint(sentry.LastShotEnd), sentry.LastShotEnd), Is.LessThan(.001f));
        Assert.That(pilot.CurrentHealth, Is.EqualTo(100f));
    }

    [Test]
    public void PulseDivertsWithoutFreeDamageAndSuppressesACommittedShot()
    {
        Lock();
        var decoy = Floor + new Vector3(2, 0, 4);
        Assert.That(sentry.Pulse(Floor, decoy), Is.True);
        Assert.That(sentry.Pulse(Floor, Floor), Is.False);
        Assert.That(sentry.AimPoint, Is.EqualTo(decoy + Vector3.up * 1.12f));
        Assert.That(sentry.IsCharging || sentry.Alerted || sentry.HasLineOfSight, Is.False);
        Step(325);
        Assert.That(sentry.Jammed, Is.True);
        Assert.That(sentry.ShotCount, Is.Zero);
        Assert.That(sentry.Health, Is.EqualTo(sentry.MaxHealth));
        Assert.That(pilot.CurrentHealth, Is.EqualTo(100f));
    }

    [TestCase(true, false, 2)]
    [TestCase(false, false, 6)]
    [TestCase(false, true, 3)]
    public void PhysicalHitAreasRecordOneDefeatAndStayDisabledAfterReload(bool weak, bool jam, int rounds)
    {
        rig.Head.LookAt(pilot.PlayerCamera.transform.position);
        Physics.SyncTransforms();
        if (jam) Assert.That(sentry.Pulse(Floor, Floor + Vector3.forward), Is.True);
        int impacts = 0, defeats = 0;
        sentry.Struck += _ => ++impacts;
        sentry.DestroyedByPlayer += unit =>
        {
            ++defeats;
            Assert.That(owner.Cleared(unit.Id), Is.True);
            Assert.That(unit.Disabled, Is.True);
        };
        for (int i = 0; i < rounds; ++i)
        {
            Vector3 point = weak ? (i == 0 ? sentry.WeakLeft : sentry.WeakRight) : rig.Head.position;
            var volume = AimAt(point, out var hit);
            Assert.That(volume, Is.Not.Null);
            Assert.That(volume.Weak, Is.EqualTo(weak));
            Assert.That(volume.ApplyDamage(hit), Is.True);
            Assert.That(sentry.LastHitWeak, Is.EqualTo(weak));
            Assert.That(sentry.LastImpactDirection, Is.EqualTo(hit.Direction));
            Assert.That(sentry.LastImpactPoint, Is.EqualTo(hit.Point));
            Assert.That(sentry.Disabled, Is.EqualTo(i == rounds - 1));
        }
        Assert.That(impacts, Is.EqualTo(rounds));
        Assert.That(defeats, Is.EqualTo(1));
        Assert.That(owner.DisabledEnemies, Is.EqualTo(1));
        Assert.That(sentry.Health, Is.Zero);
        Assert.That(sentry.Pulse(Floor, Floor), Is.False);
        foreach (var body in sentry.GetComponentsInChildren<Collider>()) Assert.That(body.enabled, Is.False);
        var restored = Mount("R04_A");
        restored.Advance(2f);
        Assert.That(restored.Disabled, Is.True);
        Assert.That(rig.Collapse, Is.EqualTo(1f));
        Assert.That(restored.ShotCount, Is.Zero);
        Assert.That(owner.DisabledEnemies, Is.EqualTo(1));
        foreach (var body in restored.GetComponentsInChildren<Collider>()) Assert.That(body.enabled, Is.False);
    }
}

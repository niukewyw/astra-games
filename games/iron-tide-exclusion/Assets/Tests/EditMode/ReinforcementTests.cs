using NUnit.Framework;
using UnityEngine;

public sealed class ReinforcementTests
{
    [TestCase(EnemyType.Scout, false)]
    [TestCase(EnemyType.Guardian, false)]
    [TestCase(EnemyType.Guardian, true)]
    public void VeteranPacingKeepsTheWeaponAndWarningWindow(EnemyType type, bool leader)
    {
        var spec = leader ? SentinelTuning.EliteGuardian() : SentinelTuning.For(type);
        var mission = SentinelTuning.For(type);
        mission.Speed *= 1.1f;
        mission.ReactionSeconds *= .75f;
        mission.ShotInterval *= .82f;
        mission.Damage *= 1.42f;
        var adjusted = CombatEncounter.ReinforcementTuning(type, spec, mission, leader);
        Assert.That(adjusted.IsValid, Is.True);
        Assert.That(adjusted.Health, Is.EqualTo(spec.Health));
        Assert.That(adjusted.Damage, Is.EqualTo(spec.Damage));
        Assert.That(adjusted.Speed, Is.EqualTo(spec.Speed * 1.1f).Within(.0001f));
        Assert.That(adjusted.ReactionSeconds, Is.EqualTo(leader ? .28f : mission.ReactionSeconds).Within(.0001f));
        Assert.That(adjusted.WindupSeconds, Is.EqualTo(spec.WindupSeconds));
        Assert.That(adjusted.ShotInterval, Is.EqualTo(leader ? 1.7f : mission.ShotInterval).Within(.0001f));
        if (leader) Assert.That(CombatEncounter.ValidElite(adjusted), Is.True);
    }

    [Test]
    public void CasualPacingPreservesCustomLeaderAuthorship()
    {
        var leader = SentinelTuning.EliteGuardian();
        leader.WindupSeconds = .8f;
        leader.Damage = 7f;
        var mission = SentinelTuning.For(EnemyType.Guardian);
        mission.WindupSeconds *= 1.35f;
        mission.ShotInterval *= 1.25f;
        mission.Health *= .8f;
        mission.Damage *= .55f;
        var adjusted = CombatEncounter.ReinforcementTuning(EnemyType.Guardian, leader, mission, true);
        Assert.That(adjusted.Health, Is.EqualTo(leader.Health));
        Assert.That(adjusted.Damage, Is.EqualTo(leader.Damage));
        Assert.That(adjusted.WindupSeconds, Is.EqualTo(1.08f).Within(.0001f));
        Assert.That(adjusted.ShotInterval, Is.EqualTo(leader.ShotInterval * 1.25f).Within(.0001f));
        Assert.That(CombatEncounter.ValidElite(adjusted), Is.True);
    }

    [Test]
    public void StandardMissionLeavesBothWeaponsAndLeaderUnchanged()
    {
        foreach (var type in new[] { EnemyType.Guardian, EnemyType.Scout })
        {
            var plain = SentinelTuning.For(type);
            Assert.That(CombatEncounter.ReinforcementTuning(type, plain, plain, false), Is.EqualTo(plain));
        }
        var elite = SentinelTuning.EliteGuardian();
        var baseline = SentinelTuning.For(EnemyType.Guardian);
        Assert.That(CombatEncounter.ReinforcementTuning(EnemyType.Guardian, elite, baseline, true), Is.EqualTo(elite));
    }
}

public sealed class SentinelSquadRadioTests
{
    private GameObject root;
    private CombatEncounter mission;
    private EnemyAI[] actors;
    private SentinelSquad team;

    [SetUp]
    public void Open()
    {
        root = new GameObject("Radio fixture");
        mission = root.AddComponent<CombatEncounter>();
        actors = new EnemyAI[CombatEncounter.SquadSize];
        for (int i = 0; i < actors.Length; i++)
        {
            var host = new GameObject("Listener " + i);
            host.transform.SetParent(root.transform, false);
            host.transform.localPosition = Vector3.right * i;
            actors[i] = host.AddComponent<EnemyAI>();
        }
        team = new SentinelSquad(mission, actors, SquadFormation.Crossfire);
    }

    [TearDown]
    public void Close() => Object.DestroyImmediate(root);

    [Test]
    public void NoBroadcastWithoutLiveRecipientsWithinRange()
    {
        actors[1].enabled = false;
        actors[2].transform.position = Vector3.forward * 25;
        Assert.That(team.Publish(0, Vector3.back, 1), Is.False);
        Assert.That(mission.BeyondRadioRange, Is.EqualTo(1));
        actors[2].gameObject.SetActive(false);
        Assert.That(team.Publish(0, Vector3.back, 2), Is.False);
        Assert.That(mission.NoRadioPartner, Is.EqualTo(1));
        Assert.That(mission.RadioReports, Is.Zero);
    }

    [Test]
    public void SenderLossCancelsUndeliveredPacketsOnly()
    {
        var first = new SentinelAwareness();
        var second = new SentinelAwareness();
        Assert.That(team.Publish(0, Vector3.left, 1), Is.True);
        Assert.That(team.TryReceive(1, ref first, 1.1f), Is.False);
        Assert.That(team.TryReceive(1, ref first, 1.4f), Is.True);
        team.Withdraw(0);
        Assert.That(team.TryReceive(2, ref second, 1.5f), Is.False);
        Assert.That(first.FromRadio && first.Remembered(1.6f), Is.True);
        Assert.That(mission.ReportsReceived, Is.EqualTo(1));
        Assert.That(mission.RadioInterrupted, Is.EqualTo(1));
    }

    [Test]
    public void RangeAndParticipationAreCheckedAtBothEnds()
    {
        var first = new SentinelAwareness();
        var second = new SentinelAwareness();
        actors[2].transform.position = Vector3.right * 25;
        Assert.That(team.Publish(0, Vector3.left, 1), Is.True);
        actors[2].transform.position = Vector3.right;
        actors[1].transform.position = Vector3.right * 25;
        Assert.That(team.TryReceive(2, ref second, 1.4f), Is.False);
        Assert.That(team.TryReceive(1, ref first, 1.4f), Is.False);
        Assert.That(mission.ReportsReceived, Is.Zero);
    }

    [Test]
    public void NewerReportWaitsForShortOwnSightPreferenceThenArrivesOnlyOnce()
    {
        var contact = new SentinelAwareness();
        contact.Observe(Vector3.right, 1f);
        contact.LoseSight();
        Assert.That(team.Publish(0, Vector3.left, 1.1f), Is.True);
        Assert.That(team.TryReceive(1, ref contact, 1.5f), Is.False);
        Assert.That(team.TryReceive(1, ref contact, 1.8f), Is.True);
        Assert.That(team.TryReceive(1, ref contact, 1.9f), Is.False);
        Assert.That(contact.Position, Is.EqualTo(Vector3.left));
        Assert.That(contact.Visible || contact.Pursuing(1.9f), Is.False);
        Assert.That(mission.ReportsReceived, Is.EqualTo(1));
    }

    [Test]
    public void OwnLaterClueIsNeverDisplacedByStaleOrRepeatedBroadcast()
    {
        var contact = new SentinelAwareness();
        Assert.That(team.Publish(0, Vector3.left, 1), Is.True);
        Assert.That(contact.Hear(Vector3.right, 1.25f), Is.True);
        Assert.That(team.TryReceive(1, ref contact, 1.5f), Is.False);
        Assert.That(team.TryReceive(1, ref contact, 2.5f), Is.False);
        Assert.That(contact.Position, Is.EqualTo(Vector3.right));
        Assert.That(mission.SupersededReports, Is.EqualTo(1));
    }
}

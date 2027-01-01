using System;
using System.Collections.Generic;
using NUnit.Framework;

public sealed class SquadRosterTests
{
    [TestCase(0, 3)]
    [TestCase(1, 2)]
    [TestCase(2, 2)]
    [TestCase(3, 1)]
    [TestCase(4, 2)]
    [TestCase(5, 1)]
    [TestCase(6, 1)]
    [TestCase(7, 0)]
    public void ResumeRequiresOnlyTheSurvivingSlotsWithoutRenumbering(int killedMask, int count)
    {
        var dead = new HashSet<string>(StringComparer.Ordinal) { "PierAlarm_0" };
        for (int i = 0; i < CombatEncounter.SquadSize; ++i)
            if ((killedMask & (1 << i)) != 0) dead.Add("TowerWatch_" + i);

        var roster = new SquadRoster();
        Assert.That(roster.Read("TowerWatch", dead.Contains), Is.True);
        Assert.That(roster.Count, Is.EqualTo(count));
        var tuning = SentinelTuning.EliteGuardian();
        Assert.That(roster.DeploymentError(count, count, true, tuning), Is.Null);
        for (int slot = 0; slot < CombatEncounter.SquadSize; ++slot)
        {
            bool alive = (killedMask & (1 << slot)) == 0;
            Assert.That(roster.Contains(slot), Is.EqualTo(alive));
            Assert.That(roster.MemberId(slot), Is.EqualTo(alive ? "TowerWatch_" + slot : null));
        }
        if (count == 0)
        {
            Assert.That(roster.DeploymentError(0, 0, true, default), Is.Null);
            return;
        }
        Assert.That(roster.DeploymentError(count - 1, count, true, tuning), Is.EqualTo("invalid_wave"));
        Assert.That(roster.DeploymentError(count, count - 1, true, tuning), Is.EqualTo("capacity"));
        Assert.That(roster.DeploymentError(count, count, true, default),
            Is.EqualTo((killedMask & 1) == 0 ? "invalid_elite" : null));
    }

    [Test]
    public void RetryingAHiddenSpawnReusesNamesButRefreshesCasualties()
    {
        var roster = new SquadRoster();
        var dead = new HashSet<string>(StringComparer.Ordinal);
        Predicate<string> retired = dead.Contains;
        Assert.That(roster.Read("PierAlarm", retired), Is.True);
        string survivor = roster.MemberId(2);
        dead.Add("PierAlarm_0");
        dead.Add("PierAlarm_1");
        for (int i = 0; i < 64; i++)
        {
            Assert.That(roster.Read("PierAlarm", retired), Is.True);
            Assert.That(roster.Count, Is.EqualTo(1));
            Assert.That(roster.MemberId(2), Is.SameAs(survivor));
        }
        Assert.That(roster.Read("TowerWatch", retired), Is.True);
        Assert.That(roster.Count, Is.EqualTo(3));
        Assert.That(roster.MemberId(0), Is.EqualTo("TowerWatch_0"));
        Assert.That(roster.Read("PierAlarm", retired), Is.True);
        Assert.That(roster.Count, Is.EqualTo(1));
        Assert.That(roster.MemberId(2), Is.EqualTo(survivor));
    }

    [Test]
    public void InvalidOrInterruptedReadCannotLeaveAPartialRoster()
    {
        var roster = new SquadRoster();
        Assert.That(roster.Read(new string('a', 158), null), Is.True);
        Assert.That(roster.MemberId(2).Length, Is.EqualTo(160));
        foreach (string invalid in new[] { null, "", "  ", "wave\nnext", new string('x', 159) })
        {
            Assert.That(roster.Read(invalid, null), Is.False);
            Assert.That(roster.Count, Is.Zero);
            Assert.That(roster.MemberId(0), Is.Null);
        }
        Assert.Throws<InvalidOperationException>(() => roster.Read("Wave", id =>
            id == "Wave_1" ? throw new InvalidOperationException() : false));
        Assert.That(roster.Count, Is.Zero);
        Assert.That(roster.MemberId(0), Is.Null);
        Assert.That(roster.MemberId(-1), Is.Null);
        Assert.That(roster.MemberId(32), Is.Null);
        Assert.That(roster.Read("Wave", null), Is.True);
        Assert.That(roster.Count, Is.EqualTo(3));
    }
}

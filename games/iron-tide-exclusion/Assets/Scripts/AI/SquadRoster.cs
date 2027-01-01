using System;

#if UNITY_EDITOR
[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("IronTideExclusion.Tests.EditMode")]
#endif

// Saved casualties refer to stable identifiers, never to compacted list indices.
// Reuse the three names while retrying a wave whose safe positions are temporarily blocked.
internal sealed class SquadRoster
{
    private const int MaxIdentifierLength = 160; // CheckpointData identifier limit.
    private readonly string[] identifiers = new string[CombatEncounter.SquadSize];
    private string currentWave;
    private int aliveMask;

    public int Count { get; private set; }
    public bool Contains(int slot) => (uint)slot < (uint)identifiers.Length && (aliveMask & (1 << slot)) != 0;
    public string MemberId(int slot) => Contains(slot) ? identifiers[slot] : null;

    public bool Read(string waveId, Predicate<string> defeated)
    {
        Count = aliveMask = 0;
        if (waveId == null) return false;
        if (!string.Equals(currentWave, waveId, StringComparison.Ordinal))
        {
            if (string.IsNullOrWhiteSpace(waveId) || waveId.Length > MaxIdentifierLength - 2) return false;
            foreach (char c in waveId) if (char.IsControl(c)) return false;
            for (int slot = 0; slot < identifiers.Length; ++slot)
                identifiers[slot] = $"{waveId}_{slot}";
            currentWave = waveId;
        }
        // Re-read defeat state even when the previous attempt used the same identifiers.
        int mask = 0, count = 0;
        for (int slot = 0; slot < identifiers.Length; ++slot)
        {
            if (defeated?.Invoke(identifiers[slot]) == true) continue;
            mask |= 1 << slot;
            count++;
        }
        aliveMask = mask;
        Count = count;
        return true;
    }

    public string DeploymentError(int candidateCount, int freeSlots, bool eliteLeader, SentinelTuning elite)
    {
        // A wiped wave is still recorded as deployed. No factory, navmesh or elite is needed.
        if (Count == 0) return null;
        if (candidateCount < Count) return "invalid_wave";
        if (freeSlots < Count) return "capacity";
        if (eliteLeader && Contains(0) && !CombatEncounter.ValidElite(elite)) return "invalid_elite";
        return null;
    }
}

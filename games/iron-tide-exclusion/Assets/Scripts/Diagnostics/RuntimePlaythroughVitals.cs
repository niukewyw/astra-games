#if TIDE_QA
using UnityEngine;

// MissionDirector grants the regular between-stage refill at order 130.
// Take a read-only sample on either side so a hit followed by a refill in
// the very same frame is still counted. The operator writes no player data.
[DefaultExecutionOrder(129)]
public sealed class RuntimePlaythroughVitals : MonoBehaviour
{
    internal RuntimePlaythrough Owner;
    private void Update()
    {
        if(Owner)Owner.SampleVitals();
    }
}
#endif

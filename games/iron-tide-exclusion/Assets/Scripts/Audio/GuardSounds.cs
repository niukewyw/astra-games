using UnityEngine;

public sealed partial class AudioFeedback
{
    private AudioClip latchT6,catchT6,fullT6,returnT6,closeT6;
    private float nextCatch;
#if TIDE_QA
    internal bool GuardVoicesForProbe=>latchT6 && catchT6 && fullT6 && returnT6 && closeT6;
#endif
    internal void GuardOpen(Vector3 at)
    {
        nextCatch=0f;
        One(latchT6??=Load("T6Latch"),at,.294f,1,.06f,64);
    }
    internal void GuardBlock(Vector3 at,int lamps,bool charged)
    {
        if(charged)
            One(fullT6??=Load("T6Full"),at,.458f,1,.08f,37);
        else if(nextCatch<=Time.time)
            One(catchT6??=Load("T6Catch"),at,.417f,.843f+.045f*lamps,.097f,42);
        nextCatch=Time.time+.068f;
    }
    internal void GuardClose(Vector3 at,int lamps)
    {
        if(lamps==0)One(closeT6??=Load("T6Close"),at,.287f,1f,.05f,65);
        else One(returnT6??=Load("T6Return"),at,.363f+.037f*lamps,1.18f-.035f*lamps,.124f,36);
    }
}

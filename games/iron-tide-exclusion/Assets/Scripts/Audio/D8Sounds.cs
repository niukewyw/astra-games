using UnityEngine;

public sealed partial class AudioFeedback
{
    private AudioClip d8Draw,d8Fore,d8Back,d8Hit,d8Spin,d8Drop,d8Crush,d8Brake;
    private AudioSource d8Motor;
    internal void D8Stop()
    {
        // The voice can be reclaimed by another effect in a crowded room.
        if(d8Motor && d8Motor.clip==d8Spin)d8Motor.Stop();
        d8Motor=null;
    }

    internal void D8Play(Vector3 point,D8Action.Cue cue)
    {
        if(cue==D8Action.Cue.None)return;
        if((cue&D8Action.Cue.Draw)!=0)One(d8Draw??=Load("D8Draw"),point,.369f,.984f,.05f,64);
        if((cue&D8Action.Cue.Swing)!=0)One(d8Fore??=Load("D8Swing"),point,.357f,1,.04f,58);
        if((cue&D8Action.Cue.Back)!=0)One(d8Back??=Load("D8Back"),point,.381f,1,.04f,58);
        if((cue&D8Action.Cue.Spin)!=0)d8Motor=One(d8Spin??=Load("D8Coil"),point,.412f,1,.05f,55);
        if((cue&(D8Action.Cue.Drop|D8Action.Cue.Brake|D8Action.Cue.Holstered))!=0)
        {
            D8Stop();
            if((cue&D8Action.Cue.Drop)!=0)One(d8Drop??=Load("D8Plunge"),point,.459f,.976f,.06f,45);
            else One(d8Brake??=Load("D8Brake"),point,.354f,1,.04f,65);
        }
    }

    internal void D8Contact(Vector3 point,D8Action state)
    {
        if(state.Heavy)One(d8Crush??=Load("D8Crush"),point,.49f+.243f*state.Charge,1.124f-.221f*state.Charge,.68f,36);
        else One(d8Hit??=Load("D8Impact"),point,.54f,state.Reverse?.922f:1.041f,.678f,48);
    }
#if UNITY_EDITOR || TIDE_QA
    internal bool D8Cues=>d8Draw && d8Fore && d8Back && d8Hit && d8Spin && d8Drop && d8Crush && d8Brake;
    internal bool D8Spinning=>d8Motor && d8Motor.clip==d8Spin && d8Motor.isPlaying;
#endif
}

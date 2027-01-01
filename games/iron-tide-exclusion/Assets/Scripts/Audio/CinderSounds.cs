using UnityEngine;

public sealed partial class AudioFeedback
{
    // Load on first contact, keeping all five spatial cues in the existing
    // priority mixer. TimeScale and the player's effects setting apply equally.
    private AudioClip clawLeft,clawRight,raiseShell,mandibles,breakShell;
    private void LoadCinder()
    {
        if(raiseShell)return;
        clawLeft=Load("CinderToeL");
        clawRight=Load("CinderToeR");
        raiseShell=Load("CinderRattle");
        mandibles=Load("CinderBite");
        breakShell=Load("CinderFall");
    }

    internal void CinderStep(Vector3 place,int index,bool left)
    {
        LoadCinder();
        One(left?clawLeft:clawRight,place-Vector3.up*.35f,.378f,.823f+.058f*index,1f,112);
    }

    internal void CinderRise(Vector3 place)
    {
        LoadCinder();
        One(raiseShell,place,.71f,MissionSession.Difficulty=="casual"?.78f:1f,.93f,34);
    }

    internal void CinderSnap(Vector3 place)
    {
        LoadCinder();
        One(mandibles,place,.53f,1f,.98f,56);
    }

    internal void CinderBreak(Vector3 place)
    {
        LoadCinder();
        One(breakShell,place,.56f,.83f,.98f,79);
    }
}

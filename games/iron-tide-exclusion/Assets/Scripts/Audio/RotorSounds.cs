using UnityEngine;

public sealed partial class AudioFeedback
{
    private AudioClip rotorSend,rotorTurn,rotorCatch,rotorLoss;
#if UNITY_EDITOR || TIDE_QA
    internal bool RotorVoicesForProbe=>rotorSend && rotorTurn && rotorCatch && rotorLoss;
#endif
    internal void RotorSend(Vector3 at) =>
        One(rotorSend??=Load("R8Send"),at,.292f,1f,.33f,71);
    internal void RotorTurn(Vector3 at) =>
        One(rotorTurn??=Load("R8Turn"),at,.365f,1f,.72f,69);
    internal void RotorCatch(Vector3 at) =>
        One(rotorCatch??=Load("R8Catch"),at,.41f,1f,.12f,60);
    internal void RotorLost(Vector3 at) =>
        One(rotorLoss??=Load("R8Lost"),at,.56f,1f,.62f,54);
}

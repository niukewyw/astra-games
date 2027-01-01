using UnityEngine;

[RequireComponent(typeof(BoxCollider)),DisallowMultipleComponent]
public sealed class BathyalConsole : MonoBehaviour,IInteractable
{
    private BathyalWinch drive;
    internal void Bind(BathyalWinch winch)=>drive=winch;
    public InteractionHint Prompt=>drive?drive.Status:default;
    public void Interact(PlayerController player)
    {
        if(drive)drive.Operate(player);
    }
}

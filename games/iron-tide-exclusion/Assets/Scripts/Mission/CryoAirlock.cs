using UnityEngine;

/// <summary>Slide both service doors into their wall pockets before building navigation.</summary>
[DisallowMultipleComponent]
public sealed class CryoAirlock : MonoBehaviour
{
    [SerializeField] private Transform left,right;
    [SerializeField] private BoxCollider westBlock,eastBlock;
    [SerializeField] private Renderer lamp;
    public bool Opened {get;private set;}
#if UNITY_EDITOR
    public void Author(Transform a,Transform b,BoxCollider l,BoxCollider r,Renderer panel,bool west)
    {
        left=a;right=b;westBlock=l;eastBlock=r;lamp=panel;
    }
#endif
    public void Open()
    {
        if(Opened)return;
        WorkshopAnchor.Pin(left);
        WorkshopAnchor.Pin(right);
        left.position-=transform.right*1.54f;
        right.position+=transform.right*1.54f;
        westBlock.enabled=eastBlock.enabled=false;
        Opened=true;
        CryoRecovery.Illuminate(lamp,new MaterialPropertyBlock(),new Color(.13f,1,.51f),1.73f);
    }
}

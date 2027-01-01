using UnityEngine;

[DisallowMultipleComponent]
public sealed class TideLatch : MonoBehaviour,IInteractable
{
    private TideOperation host;
    private TideProfile settings;
    private TideLatchRig rig;
    private BoxCollider shield;
    private readonly TideFuse[] vials=new TideFuse[2];
    private float started=-1;
    private int index;
    private bool moving;
    public int ShatteredMask {get;private set;}
    public Vector3 Handle=>rig.Handle.position;
    public Vector3 Tube(int id)=>id==0?rig.TubeL.position:rig.TubeR.position;
    public bool Cleared=>ShatteredMask==3;
    public bool Open {get;private set;}
    public InteractionHint Prompt=>Cleared?"压差已归零":Open?"":moving?"护板移动中":InteractionHint.Use("扳下泄压柄");
    public void Bind(TideOperation site,int id)
    {
        index=id; host=site; settings=site.Deck.Profile;
        rig=gameObject.AddComponent<TideLatchRig>();
        rig.Bind(transform);
        // Ray volumes move out of the way with the shutters. The main casing
        // remains solid for both line of sight and the static navigation mesh.
        var casing=gameObject.AddComponent<BoxCollider>();
        gameObject.layer=RuntimeNavMeshBuilder.GeometryLayer;
        casing.size=new Vector3(2.2f,2.44f,.52f);
        casing.center=new Vector3(0,1.22f,.20f);
        shield=gameObject.AddComponent<BoxCollider>();
        shield.size=new Vector3(1.17f,1.08f,.068f);
        shield.center=new Vector3(0,1.48f,.638f);
        for(int k=0;k<2;k++)
        {
            var node=new GameObject("TideFuse "+k).transform;
            node.SetParent(transform,false);
            node.position=Tube(k);
            vials[k]=node.gameObject.AddComponent<TideFuse>();
            vials[k].Install(this,k);
        }
        Restore(0);
    }
    internal void Restore(int mask)
    {
        ShatteredMask=mask;
        started=-1;
        Apply(Cleared?1:0);
    }
    private void Apply(float fraction)
    {
        Open=fraction>=.99f && !Cleared;
        moving=started>=0 && !Open && !Cleared;
        shield.enabled=fraction<.99f;
        for(int i=0;i<2;i++) vials[i].Expose(Open && (ShatteredMask&(1<<i))==0);
        rig.SetState(fraction,ShatteredMask);
    }
    public void Interact(PlayerController player)
    {
        if(!player || Cleared || started>=0 || MissionDirector.IsGameOver || ProductMenuController.IsPaused) return;
        started=Time.time;
        Apply(0);
        AudioFeedback.Instance?.PlayDoorAt(Handle);
        HUDController.Instance?.ShowMessage("击碎两支冷却管  ·  永久关闭这一侧的蒸汽",2.8f);
        NoiseSystem.Emit(Handle,14f,.64f,player.gameObject);
    }
    internal bool Burst(int side)
    {
        int bit=1<<side;
        if(!Open || (ShatteredMask&bit)!=0 || MissionDirector.IsGameOver) return false;
        ShatteredMask|=bit;
        Apply(1);
        NoiseSystem.Emit(Tube(side),18f,.9f,gameObject);
        if(Cleared)
        {
            started=-1;
            host.Unlock(index);
        }
        else
        {
            HUDController.Instance?.ShowMessage("一侧已泄压  ·  击碎余下的冷却管",2.6f);
        }
        return true;
    }
    private void Update()
    {
        if(started<0 || Time.deltaTime<=0 || MissionDirector.IsGameOver) return;
        float elapsed=Time.time-started;
        bool wasOpen=Open;
        if(elapsed>=settings.openSeconds+settings.holdSeconds+settings.closeSeconds)
        {
            started=-1;
            HUDController.Instance?.ShowMessage("防护板已复位  ·  再次操作泄压柄",2.45f);
        }
        Apply(settings.DoorOpening(elapsed));
        if(wasOpen&&!Open) AudioFeedback.Instance?.PlayDoorAt(Handle);
    }
}

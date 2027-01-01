using System;
using UnityEngine;

/// <summary>Reusable supplies. Empty weapons can always draw an emergency magazine.</summary>
public sealed class SupplyLocker : MonoBehaviour,IInteractable
{
    private const float RefillDelay=28f;
    private Transform doorL,doorR,ammo,med;
    private Quaternion closedL,closedR;
    private Renderer display;
    private MaterialPropertyBlock block;
    private float started,open;
    public bool Spent { get; private set; }
    public float ReadyIn => Spent ? Mathf.Max(0f,started+RefillDelay-Time.time) : 0f;
    public bool Complete => open>=1;
    private bool emergency;
    public InteractionHint Prompt => !Spent ? InteractionHint.Use("补充生命、弹药与装置") :
        emergency ? InteractionHint.Use("取用应急弹药") : $"补给准备中  ·  {Mathf.CeilToInt(ReadyIn)} 秒";
    public void Install()
    {
        var asset=Resources.Load<GameObject>("Station/FoundrySupply");
        if(!asset) throw new InvalidOperationException("Supply cabinet is not installed");
        var model=Instantiate(asset,transform,false);
        var nodes=model.GetComponentsInChildren<Transform>(true);
        Transform Part(string key)
        {
            var part=Array.Find(nodes,node=>node.name==key);
            if(!part) throw new InvalidOperationException("Incomplete supply "+key);
            return part;
        }
        display=Part("Signal_Supply").GetComponent<Renderer>();
        ammo=Part("SupplyAmmo"); med=Part("SupplyMed");
        doorL=Part("SupplyDoor_L"); doorR=Part("SupplyDoor_R");
        closedL=doorL.rotation;closedR=doorR.rotation;
        block=new MaterialPropertyBlock();
        gameObject.layer=RuntimeNavMeshBuilder.GeometryLayer;
        var box=gameObject.AddComponent<BoxCollider>();
        box.size=new Vector3(1.68f,2.05f,.81f);
        box.center=Vector3.up*1.025f;
        started=-10f;
        Apply(Spent ? 1f:0f);
        Light(Spent);
    }
    public void Interact(PlayerController player)
    {
        if (!player || MissionDirector.IsGameOver || ProductMenuController.IsPaused) return;
        var gun=player.GetComponentInChildren<WeaponSystem>();
        if(!gun) return;
        if (Spent)
        {
            if (gun.Empty && Complete)
            {
                gun.Resupply(0,15);
                AudioFeedback.Instance?.PlayMechanism(transform.position,2,false);
                HUDController.Instance?.ShowMessage("应急配给  ·  棱镜备弹 +15",2f);
            }
            return;
        }
        // Emergency kits are never consumed by examining a cabinet at full strength.
        float heal=player.Recover(40f);
        int ammoAdded=gun.Resupply(0,54)+gun.Resupply(1,12)+gun.Resupply(2,6);
        int tools=player.Kit?player.Kit.Refill():0;
        if(heal<=0 && ammoAdded+tools==0)
        {
            HUDController.Instance?.ShowMessage("生命、弹药与装置已满",1.8f);
            return;
        }
        Spent=true;
        started=Time.time;
        Light(true);
        AudioFeedback.Instance?.PlayDoorAt(transform.position+Vector3.up);
        NoiseSystem.Emit(transform.position,9f,.45f,gameObject);
        HUDController.Instance?.ShowMessage($"补给  ·  生命 +{Mathf.CeilToInt(heal)}    弹药 +{ammoAdded}    装置 +{tools}",3f);
    }
    private WeaponSystem weapon;
    private void Update()
    {
        if(!Spent || Time.deltaTime<=0) return;
        if(ReadyIn<=0f){ResetStock();return;}
        if(open<1f) Apply(Mathf.Clamp01((Time.time-started)/.82f));
        if(!weapon && PlayerController.Instance) weapon=PlayerController.Instance.GetComponentInChildren<WeaponSystem>();
        bool next=weapon && weapon.Empty && Complete;
        if(emergency==next) return;
        emergency=next;
        Light(!next);
        ammo.gameObject.SetActive(next);
    }
    public void ResetStock()
    {
        Spent=emergency=false;
        started=-10f;
        ammo.gameObject.SetActive(true);med.gameObject.SetActive(true);
        Apply(0f);
        Light(false);
    }

    private void Apply(float t)
    {
        open=t;
        float angle=105f*Mathf.SmoothStep(0f,1f,Mathf.Clamp01(t*1.36f));
        doorL.rotation=Quaternion.AngleAxis(-angle,transform.up)*closedL;
        doorR.rotation=Quaternion.AngleAxis(angle,transform.up)*closedR;
        if(t>=.88f && ammo.gameObject.activeSelf)
        {
            ammo.gameObject.SetActive(false);
            med.gameObject.SetActive(false);
            if(started>=0f) AudioFeedback.Instance?.PlayMechanism(transform.position,2,false);
        }
    }

    private void Light(bool used)
    {
        var tint=used ? new Color(.24f,.32f,.37f) : new Color(.08f,1f,.56f);
        block.SetColor("_Color",tint*.46f);
        block.SetColor("_EmissionColor",used?tint*.24f:tint*1.42f);
        display.SetPropertyBlock(block);
    }
}

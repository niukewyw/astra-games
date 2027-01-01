#if TIDE_QA
using System;
using System.Collections;
using UnityEngine;

// A separate test case using the grip probe's established capture path.
// Runs on -inhandprobe <folder>, never alongside another input supplier.
internal sealed class RuntimeInspectionStudy
{
    internal bool Passed {get;private set;}
    internal int Samples {get;private set;}
    private static void Verify(bool ok,string detail)
    {
        if(!ok) throw new InvalidOperationException(detail);
    }
    private static bool Inside(Vector3 v) => v.z>.012f && v.x>.02f && v.x<.98f && v.y>.02f && v.y<.98f;
    private static Vector3 Local(PrismRig rig,Transform bone) => rig.transform.InverseTransformPoint(bone.position);

    internal IEnumerator Run(PlayerController player,WeaponSystem gun,Action<OperatorAction> input,Action<string> capture)
    {
        var end=new WaitForEndOfFrame();
        var settings=GameSettings.Current;
        bool comfort=settings.reducedMotion;
        try
        {
            yield return new WaitForSeconds(.71f);
            int slots=gun.SlotCount;
            var angles=new float[slots*2];
            for(int test=0;test<angles.Length;test++)
            {
                int slot=test%slots;
                bool reduced=test>=slots, heavy=gun.ProfileAt(slot).Heavy;
                string name=(slot==2?"M6":heavy?"B9":"P7")+(reduced?"-comfort":"");
                settings.reducedMotion=reduced;
                gun.PrepareForProbe(slot,23,73,6,18,magnetic:4,magneticReserve:15);
                yield return new WaitForSeconds(.25f);
                yield return end;
                var rig=gun.Rig;
                int start=gun.InspectionCount,shots=gun.Shots, rounds=gun.MagazineAmmo, stock=gun.ReserveAmmo;
                var seat=Local(rig,rig.Magazine);
                var hand=Local(rig,rig.LeftHand);
                var trigger=Local(rig,rig.RightHand);
                Quaternion closed=rig.Magazine.localRotation;
                float maxDrift=0,maxShift=0,grip=0,previous=-1;
                float[] moments=reduced ? new[]{.48f}:new[]{.22f,.409f};
                int frame=0;
                input(OperatorAction.Inspect);
                yield return null;
                input(OperatorAction.None);
                Verify(gun.Inspecting && gun.InspectionCount==start+1,"rejected "+name);
                float began=Time.time;
                while(gun.Inspecting)
                {
                    yield return end;
                    float p=gun.InspectProgress;
                    Verify(p>=previous && !gun.Drawing && !gun.Reloading && !gun.Aiming,"phase "+name);
                    previous=p;
                    maxDrift=Mathf.Max(maxDrift,Vector3.Distance(Local(rig,rig.Magazine),seat));
                    maxShift=Mathf.Max(maxShift,Vector3.Distance(Local(rig,rig.LeftHand),hand));
                    grip=Mathf.Max(grip,rig.InspectionGrip);
                    angles[test]=Mathf.Max(angles[test],Quaternion.Angle(Quaternion.identity,rig.transform.localRotation));
                    Verify(maxDrift<.00015f && Quaternion.Angle(closed,rig.Magazine.localRotation)<.12f &&
                        Vector3.Distance(trigger,Local(rig,rig.RightHand))<.00015f,"magazine or firing grip moved "+name);
                    Verify(gun.Shots==shots && gun.ReserveAmmo==stock && gun.MagazineAmmo==rounds && rig.AmmoDisplay==rounds,
                        "ammunition "+name);
                    if(frame<moments.Length && p>=moments[frame])
                    {
                        var breech=rig.Optics.WorldToViewportPoint(rig.Breech.position);
                        var magazine=rig.Optics.WorldToViewportPoint(rig.Magazine.position);
                        if(!reduced && frame==1) Verify(Inside(breech) && Inside(magazine),"receiver outside "+name);
                        Debug.Log($"INHAND_POSE id={name} phase={p:F3} receiver={breech:F3} feed={magazine:F3} grip={rig.InspectionGrip:F4} angle={angles[test]:F2}");
                        capture(name+"-"+(++frame));
                    }
                    Samples++;
                    yield return null;
                }
                yield return end;
                float duration=Time.time-began;
                Verify(frame==moments.Length && duration>=gun.InspectionSeconds-.001f && duration<gun.InspectionSeconds+.025f,
                    "inspection time "+name);
                Verify(maxShift>(heavy?.15f:.055f) && grip>.265f && angles[test]>(reduced?24:46),"reach "+name);
                Verify(Vector3.Distance(hand,Local(rig,rig.LeftHand))<.0005f && rig.InspectionWeight<.005f,"return "+name);
                Debug.Log($"INHAND_COMPLETE weapon={name} seconds={duration:F3} leftTravelMm={1000*maxShift:F2} driftMm={1000*maxDrift:F4} degrees={angles[test]:F2} ammo={rounds}/{stock}");
            }
            for(int i=0;i<slots;i++)Verify(angles[i+slots]<angles[i]*.77f,"comfort amplitude "+i);
            settings.reducedMotion=false;
            OperatorAction[] actions={OperatorAction.Fire,OperatorAction.Aim,OperatorAction.Reload,OperatorAction.ChangeWeapon,
                OperatorAction.Interact,OperatorAction.Pulse,OperatorAction.Inspect,OperatorAction.None};
            for(int i=0;i<actions.Length;i++)
            {
                gun.PrepareForProbe(0,18,44,5,12);
                yield return new WaitForSeconds(.26f);
                int count=gun.InspectionCount,shots=gun.Shots,pulses=gun.PulseCount;
                input(OperatorAction.Inspect);
                yield return null;
                input(OperatorAction.None);
                yield return new WaitForSeconds(.616f);
                yield return end;
                Verify(gun.Inspecting && gun.InspectionCount==count+1 && gun.Rig.InspectionGrip>.22f,"cancel setup "+i);
                var cancel=actions[i];
                if(cancel==OperatorAction.None)
                {
                    player.SetProbeProtection(0f);
                    Verify(player.ApplyDamage(new DamageInfo(1f,player.transform.position,Vector3.forward,null)),"damage blocked");
                    player.SetProbeProtection(100f);
                }
                else input(cancel);
                yield return null;
                yield return end;
                Verify(!gun.Inspecting,"cancel rejected "+cancel);
                if(i==0) Verify(gun.Shots==shots+1 && gun.MagazineAmmo==17 && gun.Rig.InspectionWeight==0f,"delayed shot");
                if(i==1) Verify(gun.Aiming,"delayed aim");
                if(i==2) Verify(gun.Reloading && gun.Rig.InspectionGrip>.22f,"lost feed contact");
                if(i==3) Verify(gun.Drawing && gun.LoweringWeapon && gun.CurrentSlot==1,"switch");
                if(i==5) Verify(gun.PulseCount==pulses+1,"pulse");
                if(i!=1) input(OperatorAction.None);
                if(i<4)
                {
                    if(i==1) yield return new WaitForSeconds(.186f);
                    if(i==2) yield return new WaitForSeconds(.21f);
                    if(i==3) yield return new WaitForSeconds(.05f);
                    if(i!=0) yield return end;
                    capture("cancel-"+cancel);
                }
                input(OperatorAction.None);
                Debug.Log($"INHAND_CANCEL operation={(i==7?"Damage":cancel.ToString())} immediate=True");
            }
            Passed=Samples>=360;
        }
        finally { settings.reducedMotion=comfort; }
    }
}
#endif

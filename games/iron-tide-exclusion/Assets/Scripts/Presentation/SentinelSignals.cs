using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>Reads the AI's decisions after aiming and IK. Never computes an attack or acquires the player.</summary>
// Probe fixtures also own a dynamic mesh in Edit Mode. Register their
// destruction callback there, while leaving all autonomous updates in Play Mode.
[ExecuteAlways,DisallowMultipleComponent,DefaultExecutionOrder(40)]
public sealed class SentinelSignals : MonoBehaviour
{
    private static readonly int Emission = Shader.PropertyToID("_EmissionColor");
    private static readonly int Tint = Shader.PropertyToID("_Color");
    private static readonly Color Idle = new Color(1.7f,1.4f,1.1f);
    private static readonly Color Armed = new Color(4.3f,.48f,.16f);
    private static readonly Color Charge = new Color(8f,4.5f,2.1f);
    private EnemyAI actor;
    private SentinelPose pose;
    private bool heavy, charging, firing;
    private MeshRenderer[] lamps, beacons, plates, tools, remaining;
    private SentinelEffects transient;
    private Transform eye;
    private bool dark;
    private MaterialPropertyBlock lightBlock, shellBlock;
    private readonly Collider[] zones = new Collider[2];
    private Color previous, previousBeacon, previousPlate;
    private MaterialPropertyBlock strikeBlock;
    private SentinelPose.ImpactZone[] plateZones,otherZones;
    private SentinelPose.ImpactZone previousStrike;
    public float StrikeBrightness { get; private set; }
    public int StruckSurfaces { get; private set; }

    public void Bind(EnemyAI source, SentinelPose skeleton)
    {
        if (!source || source.transform!=transform) throw new InvalidOperationException("Sentinel has no owner.");
        if(actor==source && pose==skeleton) return;
        actor=source;
        Prepare(source.Type,skeleton);
        string key=heavy ? "Shoulder" : "Duct";
        foreach (var socket in GetComponentsInChildren<Transform>())
        {
            if (socket.name==key+"L") zones[0]=AddTarget(socket);
            if (socket.name==key+"R") zones[1]=AddTarget(socket);
        }
        if (!zones[0] || !zones[1]) throw new InvalidOperationException("Missing hit zone on "+name);
        actor.Killed+=Disarm;
    }

    private void Prepare(EnemyType type, SentinelPose skeleton)
    {
        if (!skeleton || !skeleton.Bound || skeleton.transform!=transform || transient!=null)
            throw new InvalidOperationException("Invalid sentinel rig assignment.");
        pose=skeleton;
        heavy=type==EnemyType.Guardian;
        lightBlock=new MaterialPropertyBlock();
        shellBlock=new MaterialPropertyBlock();
        strikeBlock=new MaterialPropertyBlock();
        var eyes=new List<MeshRenderer>(9);
        var armor=new List<MeshRenderer>(12);
        var muzzles=new List<MeshRenderer>(6);
        var other=new List<MeshRenderer>(30);
        foreach (var part in GetComponentsInChildren<MeshRenderer>(true))
        {
            string id=part.name;
            if (id.StartsWith("Eye_Mesh",StringComparison.Ordinal) || id.StartsWith("Iris_Mesh",StringComparison.Ordinal)
                || id.StartsWith("Beacon_Mesh",StringComparison.Ordinal)) eyes.Add(part);
            else if (id.StartsWith("Torso_Mesh",StringComparison.Ordinal) || id.StartsWith("Hull_Mesh",StringComparison.Ordinal)
                || id.StartsWith("Shoulder",StringComparison.Ordinal) || id.StartsWith("Gimbal",StringComparison.Ordinal))
                armor.Add(part);
            else if(id.StartsWith("Cannon",StringComparison.Ordinal) ||
                id.StartsWith("Weapon_Mesh",StringComparison.Ordinal)) muzzles.Add(part);
            else other.Add(part);
        }
        lamps=eyes.ToArray();
        beacons=heavy ? Array.FindAll(lamps,lamp=>lamp.name.StartsWith("Beacon_Mesh",StringComparison.Ordinal)) :
            Array.Empty<MeshRenderer>();
        plates=armor.ToArray();
        tools=muzzles.ToArray();
        remaining=other.ToArray();
        plateZones=Array.ConvertAll(plates,Zone);
        otherZones=Array.ConvertAll(remaining,Zone);
        if (lamps.Length<6 || plates.Length<3 || tools.Length<(heavy ? 6 : 3))
            throw new InvalidOperationException("Missing eye, weapon or armor on "+name);
        transient=new SentinelEffects(transform,heavy);
        Paint(Idle,Color.white);
    }

    private static SentinelPose.ImpactZone Zone(MeshRenderer renderer)
    {
        // LOD meshes are siblings of the original, under the same joint.
        string node=renderer.transform.parent.name;
        if(node=="Head" || node=="Gimbal" || node=="Fin") return SentinelPose.ImpactZone.Optics;
        if(node=="WingL" || node=="DuctL" || node=="RotorL" || node=="ShoulderL" || node=="ElbowL")
            return SentinelPose.ImpactZone.Port;
        if(node=="WingR" || node=="DuctR" || node=="RotorR" || node=="ShoulderR" || node=="ElbowR")
            return SentinelPose.ImpactZone.Starboard;
        if(node=="HipL" || node=="KneeL" || node=="AnkleL" || node=="ToeL")
            return SentinelPose.ImpactZone.PortLeg;
        if(node=="HipR" || node=="KneeR" || node=="AnkleR" || node=="ToeR")
            return SentinelPose.ImpactZone.StarboardLeg;
        return SentinelPose.ImpactZone.Body;
    }

    private SphereCollider AddTarget(Transform joint)
    {
        var part=new GameObject("Ballistic volume") {layer=ShotTrace.AppendageLayer};
        part.transform.SetParent(joint,false);
        var zone=part.AddComponent<SphereCollider>();
        zone.radius=(heavy?.236f:.212f)/Mathf.Abs(joint.lossyScale.x);
        zone.isTrigger=true;
        return zone;
    }
    private void Disarm()
    {
        foreach(var volume in zones) if(volume) volume.enabled=false;
    }
    private void OnDestroy()
    {
        if(actor) actor.Killed-=Disarm;
        transient?.Release();
    }

    private void LateUpdate()
    {
        if (!Application.isPlaying || !actor || Time.deltaTime<=0f) return;
        if(!eye && PlayerController.Instance && PlayerController.Instance.PlayerCamera)
            eye=PlayerController.Instance.PlayerCamera.transform;
        if (actor.State==EnemyState.Dead)
        {
            PowerDown(actor.DeathElapsed);
            if (actor.DeathElapsed>=SentinelEffects.ExhaustTime) enabled=false;
            return;
        }
        bool alert=actor.IsWindingUp;
        bool shot=actor.FireFlashRemaining>0;
        if (alert && !charging) AudioFeedback.Instance?.EnemyWarning(pose.EyeFocus.position,heavy);
        if (shot && !firing)
        {
            Vector3 origin=actor.LastShotOrigin;
            CombatEffects.Instance?.EnemyFire(origin,actor.LastShotEnd);
            AudioFeedback.Instance?.EnemyBlast(origin,heavy);
        }
        ShowBore(alert,actor.AttackWindup01,actor.FireFlashRemaining,Time.time);
        charging=alert; firing=shot;
        Color color=actor.HasLineOfSight ? Armed : actor.IsRadioing ? new Color(3.5f,3.5f,1f)
            : Color.Lerp(Idle,new Color(3.3f,1.8f,.7f),actor.Alert01);
        if (alert) color=Color.Lerp(Armed,Charge,actor.AttackWindup01);
        if (shot || (actor.HitFlashRemaining>0f && pose.Struck==SentinelPose.ImpactZone.Optics)) color=Charge;
        Color shell=actor.IsElite ? new Color(1.12f,.79f,.54f) : Color.white;
        if (actor.IsPulseRevealed) shell=Color.Lerp(shell,new Color(.48f,1.62f,1.85f),Mathf.Clamp01(actor.PulseRevealRemaining*3));
        Paint(color,shell,actor.HitFlashRemaining,alert || shot ? -1f : actor.BraceAge,GameSettings.Current.reducedMotion);
    }

    private void ShowBore(bool alert,float windup,float flashSeconds,float time)
    {
        if (flashSeconds>0f)
            transient.Energize(eye,pose.Muzzle,0f,Mathf.Clamp01(flashSeconds*10f),time);
        else if (alert)
            transient.Energize(eye,pose.ChargingMuzzle,windup,0f,time);
        else transient.Hide();
    }

    private void PowerDown(float age)
    {
        StrikeBrightness=0f;
        StruckSurfaces=0;
        if(!dark)
        {
            float t=Mathf.SmoothStep(0f,1f,age/.185f);
            // The atlas contains coloured enamel as well as emissive channels.
            // Fade the actual lens tint and disconnect the entire powered set,
            // including the secondary barrels, rear bars and all three LODs.
            lightBlock.SetColor(Emission,Color.Lerp(Armed,Color.black,t));
            lightBlock.SetColor(Tint,Color.Lerp(Color.white,new Color(.024f,.038f,.052f),t));
            foreach(var part in lamps) part.SetPropertyBlock(lightBlock);
            shellBlock.SetColor(Emission,Color.black);
            shellBlock.SetColor(Tint,Color.Lerp(Color.white,new Color(.51f,.56f,.63f),t));
            foreach(var plate in plates) plate.SetPropertyBlock(shellBlock);
            foreach(var part in remaining) part.SetPropertyBlock(shellBlock);
            shellBlock.SetColor(Tint,Color.Lerp(Color.white,new Color(.29f,.34f,.41f),t));
            foreach(var part in tools) part.SetPropertyBlock(shellBlock);
            dark=t>=1f;
        }
        // Vent through the exposed upper edge of the broken head or duct.
        // As the scout pitches nose down the outlet transfers to its dorsal seam.
        Vector3 seam=heavy ? Vector3.Lerp(pose.EyeFocus.position,pose.Muzzle.position,.37f) :
            Vector3.Lerp(pose.EyeFocus.position,zones[1] ? zones[1].transform.position : pose.Muzzle.position,.53f);
        Vector3 source=seam+Vector3.up*(heavy?.226f:.246f)+transform.forward*(heavy?.098f:.125f);
        transient.Exhaust(eye,source,age);
    }

#if UNITY_EDITOR || TIDE_QA
    public void BindForProbe(EnemyType type,SentinelPose skeleton)=>Prepare(type,skeleton);
    public void StrikeForProbe(float remaining) => Paint(Idle,Color.white,remaining);
    internal void GuardForProbe(float age,bool reduced) => Paint(Armed,Color.white,0f,age,reduced);
    public void DriveForProbe(float time,float charge,float flash,float death=-1f)
    {
        if(death>=0) PowerDown(death);
        else ShowBore(charge>0,charge,flash,time);
    }
#endif

    private void Paint(Color signal,Color shell,float seconds=0f,float braceAge=-1f,bool reduced=false)
    {
        // One slow amber swell on the chest prism only. The optic continues
        // to convey actual sight and the barrel is reserved for firing cues.
        Color beacon=signal;
        if (heavy && braceAge>=0f)
        {
            float level=reduced ? 0f : Mathf.Sin(Mathf.PI*Mathf.Clamp01(braceAge/.85f));
            // The shared patrol atlas has a ruby #E41912 emissive strip.
            // Compensate its weak green on this prism only.
            // Higher luminance separates the defensive cue even without hue.
            const float stripGreen=25f;
            beacon=new Color(4.7f+1.2f*level,(156f+28f*level)/stripGreen,.20f);
        }
        bool changed=signal!=previous;
        if (changed)
        {
            previous=signal;
            lightBlock.SetColor(Emission,signal);
            foreach (var lamp in lamps) lamp.SetPropertyBlock(lightBlock);
        }
        if (heavy && ((changed && beacon!=signal) || (!changed && beacon!=previousBeacon)))
        {
            lightBlock.SetColor(Emission,beacon);
            foreach (var lamp in beacons) lamp.SetPropertyBlock(lightBlock);
        }
        previousBeacon=beacon;
        // Short local reflection from the struck section. The pulse does not
        // recolour the rest of the unit or override its attack warning.
        float strength=Mathf.Clamp01(seconds/.12f);
        strength*=strength;
        var zone=pose.Struck;
        if (shell==previousPlate && Mathf.Approximately(strength,StrikeBrightness) &&
            (strength==0f || zone==previousStrike)) return;
        bool clearOther=StrikeBrightness>0f;
        previousPlate=shell;
        StrikeBrightness=strength;
        shellBlock.SetColor(Tint,shell);
        shellBlock.SetColor(Emission,Idle);
        if(strength>0f)
        {
            strikeBlock.SetColor(Tint,shell*Color.Lerp(Color.white,new Color(2.15f,1.53f,1.14f),strength));
            strikeBlock.SetColor(Emission,Idle);
        }
        var normal=shell==Color.white ? null : shellBlock;
        StruckSurfaces=0;
        for(int i=0;i<plates.Length;i++)
        {
            bool hit=strength>0f && plateZones[i]==zone;
            plates[i].SetPropertyBlock(hit ? strikeBlock : normal);
            if(hit) StruckSurfaces++;
        }
        if(clearOther || strength>0f)
        {
            for(int i=0;i<remaining.Length;i++)
            {
                bool hit=strength>0f && otherZones[i]==zone;
                if(!hit && (!clearOther || otherZones[i]!=previousStrike)) continue;
                remaining[i].SetPropertyBlock(hit ? strikeBlock : null);
                if(hit) StruckSurfaces++;
            }
        }
        previousStrike=zone;
    }
}

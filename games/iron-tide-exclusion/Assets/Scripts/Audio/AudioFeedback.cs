using System;
using UnityEngine;

/// <summary>Mission-local voices. Beds retain musical time while the tactical mix follows threat.</summary>
public sealed partial class AudioFeedback : MonoBehaviour
{
    public static AudioFeedback Instance { get; private set; }
    public int LoadedCues { get; private set; }
    public float ThreatMix => blend;
    public int PlayedCues { get; private set; }
    private readonly AudioSource[] voices = new AudioSource[22];
    private readonly AudioLowPassFilter[] walls = new AudioLowPassFilter[22];
    private readonly float[] gains = new float[22];
    private AudioSource station,ambient,combat,capstan;
    private AudioClip drone,breakdown,impulse,jet,hoist;
    private AudioClip[] primary,steps,metal,handling;
    private AudioClip heavy,signal,scan,shutter,warning,tone;
    private int stepIndex, shotIndex, ricochet, voiceCursor;
    private float blend, alertUntil = -1f, duckUntil;
    private readonly float[] alertAt=new float[8];
    private Transform listener;
    private GameSettings options;

    private void Awake()
    {
        Instance = this;
        listener = PlayerController.Instance?.PlayerCamera?.transform;
        options = GameSettings.Current;
        for (int i=0;i<voices.Length;i++)
        {
            var voice = Source("Emitter "+i);
            voices[i]=voice;
            voice.rolloffMode = AudioRolloffMode.Logarithmic;
            voice.minDistance = 3.5f;
            voice.maxDistance = 35f;
            voice.dopplerLevel = 0f;
            walls[i] = voice.gameObject.AddComponent<AudioLowPassFilter>();
            walls[i].cutoffFrequency = 1850f;
            walls[i].enabled = false;
        }
        primary = new[] { Load("Prism01"), Load("Prism02") };
        heavy = Load("Caldera");
        steps = new[] { Load("Step01"),Load("Step02"),Load("Step03"),Load("Step04") };
        metal = new[] { Load("Ricochet01"),Load("Ricochet02") };
        handling = new[] { Load("Unlock"), Load("Eject"), Load("Insert") };
        signal = Load("Handshake");
        shutter = Load("Cycle");
        scan = Load("Scanner");
        warning = Load("Alert");
        tone = Load("Overtone");
        if(MissionSession.AtTide)
        {
            jet=Load("Purge");
            hoist=Load("Winch");
        }
        if(MissionSession.AtForge)jet=Load("Bleed");
        if(MissionSession.AtBathyal)hoist=Load("Capstan");
        station = Bed(MissionSession.AtBathyal?"Sounding":MissionSession.AtStratus?"Updraft":MissionSession.AtTide?"Shaft":MissionSession.AtDock?"MareHelmet":"PressureShell",false);
        if (MissionSession.AtDock)
        {
            drone=Load("LiftFans"); breakdown=Load("TurbineRupture"); impulse=Load("LoadImpulse");
        }
        ambient = Bed(MissionSession.AtTide?"Siphon":"SignalUnderIce",true);
        combat = Bed("PressureVector",false);
        Apply(options);
    }
    private AudioClip Load(string key)
    {
        var clip = Resources.Load<AudioClip>("Audio/"+key);
        if (clip == null) throw new InvalidOperationException("Missing authored sound " + key);
        LoadedCues++;
        return clip;
    }
    private AudioSource Source(string name)
    {
        var s = new GameObject(name).AddComponent<AudioSource>();
        s.transform.SetParent(transform,false);
        s.playOnAwake = false;
        s.spatialBlend = 0f;
        return s;
    }
    private AudioSource Bed(string name,bool continuous)
    {
        var layer = Source(name);
        layer.clip = Load(name);
        layer.ignoreListenerPause = continuous;
        layer.volume = 0;
        layer.loop = true;
        layer.priority = 40;
        layer.Play();
        return layer;
    }
    private void OnDestroy() { if (Instance==this) Instance = null; }
    public void Apply(GameSettings value)
    {
        options = value;
        AudioListener.volume = value.masterVolume;
        for(int i=0;i<voices.Length;i++)
            if (voices[i]) voices[i].volume = gains[i]*value.effectsVolume;
    }
    private void Update()
    {
        if (!ambient) return;
        bool active = !ProductMenuController.IsPaused && !MissionDirector.IsGameOver;
        bool tense = active && Time.time<alertUntil;
        blend = Mathf.MoveTowards(blend,tense?1:0,Time.unscaledDeltaTime*(tense?1.45f:.54f));
        float duck = active && Time.time<duckUntil ? .46f : 1f;
        float music = options.musicVolume * duck;
        float k = 1f-Mathf.Exp(-12f*Time.unscaledDeltaTime);
        ambient.volume = Mathf.Lerp(ambient.volume,(1f-blend)*music*(active ? .19f : .49f),k);
        combat.volume = Mathf.Lerp(combat.volume,blend*music*.37f,k);
        station.volume = Mathf.Lerp(station.volume,(1f-blend*.48f)*options.ambienceVolume*.32f,k);
    }

    private AudioSource One(AudioClip clip,Vector3 point,float gain,float pitch=1f,float spatial=1f,int priority=105)
    {
        if (!clip || !isActiveAndEnabled || options.effectsVolume<=0f) return null;
        int choice=-1;
        int lowest=priority;
        for (int j=0;j<voices.Length;j++)
        {
            int i=(voiceCursor+j)%voices.Length;
            if (!voices[i].isPlaying) { choice=i; break; }
            if (voices[i].priority>=lowest) { choice=i; lowest=voices[i].priority; }
        }
        if (choice<0) return null;
        voiceCursor=(choice+1)%voices.Length;
        var voice=voices[choice];
        voice.Stop();
        voice.clip=clip;
        voice.transform.position=point;
        voice.priority=priority;
        voice.spatialBlend=spatial;
        voice.pitch=pitch;
        bool behind = spatial>.45f && listener &&
            Physics.Linecast(listener.position,point,RuntimeNavMeshBuilder.GeometryMask,QueryTriggerInteraction.Ignore);
        walls[choice].enabled = behind;
        gains[choice]=gain*(behind?.56f:1f);
        voice.volume=gains[choice]*options.effectsVolume;
        voice.Play();
        PlayedCues++;
        return voice;
    }
    public void PlayShotAt(Vector3 point,bool isHeavy=false)
    {
        int cycle = shotIndex++;
        float shift = 1f+((cycle*17)%7-3)*.009f;
        One(isHeavy?heavy:primary[cycle%2],point,isHeavy?.81f:.71f,shift,0f,30);
        duckUntil=Time.time+.17f;
        alertUntil=Time.time+3.5f;
    }
    public void PlayStep(Vector3 point,bool sprint,bool crouch)
    {
        int i=stepIndex++%4;
        One(steps[i],point,crouch?.083f:sprint?.29f:.196f,.97f+.022f*i,.12f,170);
    }
    public void PlayMechanism(Vector3 point,int phase,bool isHeavy)
    {
        One(handling[phase],point,phase==0?.27f:.47f,isHeavy?.78f:1f,0f,75);
    }
    public void PlayImpact(Vector3 point,bool armored) =>
        One(metal[ricochet++%2],point,armored?.54f:.33f,armored?1.08f:.92f,1f,160);
    public void CutVent(AudioSource emitter,Vector3 at)
    {
        if(emitter && emitter.clip==jet && (emitter.transform.position-at).sqrMagnitude<.01f)
            emitter.Stop();
    }
    public AudioSource PlayVentAt(Vector3 point) => One(jet,point,.47f,1f,.96f,74);
    internal void BridgePressure(Vector3 point,bool release)
    {
        if(release) One(jet,point,.43f,1.14f,1f,73);
        else One(shutter,point,.39f,.92f,1f,79);
    }
    internal void PayCable(Vector3 point,float elapsed)
    {
        if(!MissionSession.AtBathyal)return;
        // Catch the pawl at the physical stop, including a partial stroke
        // returning after a safety trip. Do not cut a recycled voice.
        if(capstan && capstan.clip==hoist)capstan.Stop();
        capstan=One(hoist,point,.845f,1f,.38f,41);
        if(capstan && elapsed>0f)capstan.time=Mathf.Min(hoist.length-.01f,elapsed);
    }
    public void PlayLiftAt(Vector3 point) => One(hoist,point,.6f,1f,.64f,50);
    public void PlayPulseAt(Vector3 point) => One(scan,point,.55f,.92f,.04f,50);
    internal void ArrayDischarge(Vector3 point)
    {
        // The low impact follows the deck. The high electrical transient
        // retains its bearing, including when the operator turns away.
        One(tone,point,.61f,1.56f,.63f,45);
        One(metal[0],point,.38f,1.68f,.83f,57);
        One(scan,point,.53f,1.82f,.54f,53);
        One(shutter,point,.58f,.61f,.73f,59);
    }
    public void PlayRelayAt(Vector3 point) => One(signal,point,.47f,1f,.62f,54);
    public void PlayDoorAt(Vector3 point)
    {
        HUDController.Instance?.Caption("机械锁开启",point,1.05f,1);
        One(shutter,point,.72f,1.09f,1f,84);
    }
    public void PlayDamageAt(Vector3 point)
    {
        One(metal[ricochet++%2],point,.45f,.55f,0f,45);
        One(steps[3],point,.38f,.69f,0f,41);
        duckUntil=Time.time+.23f;
        alertUntil=Time.time+4f;
    }
    public AudioSource LiftRotor(Transform mount)
    {
        var voice=Source("Lift rotor");
        voice.transform.SetParent(mount,false);
        voice.clip=drone;
        voice.spatialBlend=1f;
        voice.rolloffMode=AudioRolloffMode.Logarithmic;
        voice.minDistance=5f; voice.maxDistance=46f;
        voice.dopplerLevel=.16f;
        voice.loop=true;voice.volume=0f;voice.Play();
        return voice;
    }
    public void LiftCharge(Vector3 source)
    {
        One(warning,source,.52f,.69f,.85f,25);
        One(impulse,source,.52f,1f,.3f,28);
        alertUntil=Time.time+6f;
        HUDController.Instance?.Caption("吊运机  ·  电容充能",source,1.3f,3);
    }
    public void LiftBreak(Vector3 point,bool main)
    {
        One(breakdown,point,main?.94f:.54f,main?.74f:1.31f,main?.43f:.84f,18);
        duckUntil=Time.time+.37f;
        HUDController.Instance?.Caption(main?"吊运机坠落":"散热罐破裂",point,1.48f,3);
    }

    public void EnemyWarning(Vector3 point,bool guardian)
    {
        alertUntil=Time.time+4f;
        // Coalesce only nearly coincident pulses on the same bearing. Opposite sides keep separate voices.
        var local=listener?listener.InverseTransformPoint(point):Vector3.forward;
        int sector=Mathf.RoundToInt(Mathf.Atan2(local.x,local.z)*4f/Mathf.PI)&7;
        if(Time.time<alertAt[sector]) return;
        alertAt[sector]=Time.time+.052f;
        bool behind=local.z<0;
        float weight=behind?.53f:Mathf.Abs(local.x)>local.z?.446f:.37f;
        One(warning,point,weight,(guardian?.89f:1.18f)*(behind?.94f:1),.84f,49);
    }
    public void EnemyBlast(Vector3 point,bool guardian)
    {
        alertUntil=Time.time+4f;
        One(primary[1],point,.66f,guardian?.71f:1.36f,1f,65);
        One(tone,point,.24f,guardian?.63f:1.22f,.9f,115);
    }
}

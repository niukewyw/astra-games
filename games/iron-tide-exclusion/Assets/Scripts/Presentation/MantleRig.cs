using System;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// One skinned swimmer in both the field guide and the encounter. The same joint
/// solve moves the hit sites on a headless server. Measurements in Flight are
/// millimetres, in the actor's left-handed +Z-forward coordinate frame.
/// </summary>
[DisallowMultipleComponent, DefaultExecutionOrder(75)]
public sealed class MantleRig : MonoBehaviour
{
    const int Count=23, FirstTail=18;
    const float Mm=.001f;
    [SerializeField] SkinnedMeshRenderer skin;
    [SerializeField] Transform[] joints;
    [SerializeField] Quaternion[] bind;
    [SerializeField] Vector3[] at;
    [SerializeField] Transform center,orb,fan,left,right;
    public Transform Center=>center;
    public Transform Orb=>orb;
    public Transform Fan=>fan;
    public Transform Left=>left;
    public Transform Right=>right;
    public bool Bound=>skin && center && orb && fan && left && right &&
        joints?.Length==Count && bind?.Length==Count && at?.Length==Count;

    // (rest span or depth, fully retracted span or depth, height, slope).
    // Matched to Tools/Atelier/Mantle/flight.py. Retraction changes curvature
    // along the live chambers and leaves the root of each wing attached.
    static readonly Vector4[] Wing={
        new(212,169,-92,23),new(364,238,-210,43),new(524,285,-347,56),
        new(664,329,-479,55),new(745,349,-554,43)
    };
    static readonly Vector4[] Tail={
        new(266,234,-40,19),new(365,283,-127,36),new(471,324,-222,57),
        new(595,351,-339,73),new(698,368,-439,84)
    };
    static readonly int Status=Shader.PropertyToID("_MantleStatus");
    static readonly int Damage=Shader.PropertyToID("_MantleDamage");
    EnemyAI owner;
    MaterialPropertyBlock block;
    AudioFeedback.DrawVoice warning;
    int hearing,release;
    bool dying;
    float age,priorHealth,flinch,bloom,plate,breath,hitDelay,wingFold,tailFold;

#if UNITY_EDITOR
    internal void FlightForTest(float clock,float amplitude,float open,float brace,float kick,float wing,float tail,float fall)
        =>Solve(clock,amplitude,open,brace,kick,wing,tail,fall,0);
    public void Author(SkinnedMeshRenderer source)
    {
        skin=source;
        var bones=source.bones;
        joints=new Transform[Count];
        at=new Vector3[Count];
        bind=new Quaternion[Count];
        void Link(int index,string label)
        {
            Transform part=Array.Find(bones,t=>t && t.name==label);
            if(!part)throw new InvalidOperationException("Mantle joint missing "+label);
            joints[index]=part;
            bind[index]=Quaternion.Inverse(transform.rotation)*part.rotation;
            at[index]=transform.InverseTransformPoint(part.position);
        }
        Link(0,"Float");Link(1,"Vision");Link(2,"Brow");Link(3,"Jaw");
        for(int side=0;side<2;side++)
        {
            string suffix=side==0?".L":".R";
            int i=4+7*side;
            Link(i,"Palp"+suffix);
            Link(i+1,"Bead"+suffix);
            for(int j=0;j<5;j++)Link(i+2+j,"Wing"+(j+1)+suffix);
        }
        for(int j=0;j<5;j++)Link(FirstTail+j,"Tail"+(j+1));
        if(at[0].sqrMagnitude>1e-7f || Vector3.Distance(at[1],new Vector3(0,0,.398f))>.0002f ||
            Vector3.Distance(at[2],new Vector3(0,.156f,.041f))>.0002f ||
            Vector3.Distance(at[10],new Vector3(-.745f,0,0))>.0002f ||
            Vector3.Distance(at[22],new Vector3(0,0,-.698f))>.0002f)
            throw new InvalidOperationException("Mantle bind is not the one-metre FBX frame "+at[2].ToString("F4"));
        Transform Site(string label)
        {
            var t=new GameObject(label).transform;
            t.SetParent(transform,false);
            return t;
        }
        center=Site("Mantle hull");
        orb=Site("Coral iris");
        fan=Site("Rose fan");
        left=Site("Port wing");
        right=Site("Starboard wing");
        ReferencePose();
    }
#endif

#if TIDE_QA
    internal bool HoldingVoiceForProbe=>warning.Current;
    internal int ReleasesForProbe {get;private set;}
    internal int DrawsForProbe {get;private set;}
    internal float PitchForProbe=>warning.Current?warning.voice.pitch:0;
#endif
    public void Bind(EnemyAI actor)
    {
        if(!Bound || !actor || !actor.IsMantle)throw new InvalidOperationException("Invalid Mantle owner");
        Relax();
        owner=actor;
        priorHealth=actor.CurrentHealth;
        age=Mathf.Repeat(actor.transform.position.x*.728f+actor.transform.position.z*.42f,1.8f);
        wingFold=1f-actor.MantleWingRoom;
        tailFold=1f-actor.MantleTailRoom;
        Solve(age,0,0,0,0,wingFold,tailFold,0,0);
    }
    public void Relax()
    {
        warning.End();
        owner=null;
        age=flinch=bloom=plate=breath=hitDelay=wingFold=tailFold=0;
        hearing=release=-1;
        dying=false;
        ReferencePose();
    }
    void OnDisable()=>warning.End();

    public void ReferencePose()
    {
        if(!Bound)return;
        Solve(0,0,0,0,0,0,0,0,0);
        Paint(0,0,1,0,0,0,0,false);
    }

    // Explicit simulation only. An unscaled field guide never starts a combat
    // sound, creates a collider, or reads the enemy state.
    public void Display(float dt,float opening,bool burst,bool reduced)
    {
        if(!Bound || owner)return;
        if(!reduced)age+=Mathf.Max(0,dt);
        opening=Mathf.Clamp01(opening);
        float pressure=burst?0:opening;
        Solve(age,reduced?0:.8f,opening,pressure,burst&&!reduced?1:0,0,0,0,0);
        Paint(pressure,opening,1,0,burst?1:0,0,0,reduced);
    }

    void LateUpdate()
    {
        if(!owner || !Bound || Time.deltaTime<=0)return;
        float dt=Time.deltaTime;
        bool reduced=GameSettings.Current.reducedMotion;
        bool dead=owner.State==EnemyState.Dead;
        float collapse=dead?Mathf.Clamp01(owner.DeathElapsed/.45f):0;
        bool charging=owner.MantleThreat;
        float progress=owner.MantleProgress;
        var audio=AudioFeedback.Instance;
        if(charging)
        {
            if(hearing!=owner.MantleSequence)
            {
                warning.End();
                hearing=owner.MantleSequence;
                if(audio && progress<.95f)
                {
                    warning=audio.MantleDraw(orb.position,owner.MantleDuration,progress);
#if TIDE_QA
                    if(warning.Current)DrawsForProbe++;
#endif
                }
            }
            warning.Follow(orb.position);
        }
        else warning.End();
        float elapsed=owner.MantleStrikeAge;
        if(!dead && elapsed>=0 && release!=owner.MantleSequence)
        {
            release=owner.MantleSequence;
            if(audio && elapsed<.18f)
            {
                audio.MantleSurge(orb.position);
#if TIDE_QA
                ReleasesForProbe++;
#endif
            }
        }
        if(dead)
        {
            if(!dying && audio)audio.MantleFall(center.position);
            if(dying && owner.DeathElapsed>1.3f)return;
            dying=true;
        }
        if(!dead && owner.CurrentHealth<priorHealth)
        {
            flinch=1f;
            if(audio && Time.time>=hitDelay)
            {
                hitDelay=Time.time+.09f;
                audio.MantleChip(owner.MantleWeakHit?orb.position:center.position,owner.MantleWeakHit);
            }
        }
        priorHealth=owner.CurrentHealth;
        flinch=Mathf.MoveTowards(flinch,0,dt*5.2f);
        float wave=elapsed<0?0:1f-Mathf.SmoothStep(0,1,elapsed/.292f);
        float freeze=dead?0:owner.ArcSuppressed?.13f:1;
        age+=dt*freeze;
        float shut=Mathf.SmoothStep(0f,1f,collapse);
        float degree=dead?0:owner.MantleOpen?1:charging?progress*.69f:.0f;
        plate=Mathf.MoveTowards(plate,degree,dt*(dead?8f:5.8f));
        breath=Mathf.MoveTowards(breath,charging?progress:0,dt*9.8f);
        bloom=Mathf.MoveTowards(bloom,charging?progress:0,dt*5.7f);
        wingFold=Mathf.Max(1f-owner.MantleWingRoom,shut);
        tailFold=Mathf.Max(1f-owner.MantleTailRoom,shut);
        float reaction=reduced?.23f:1f;
        Solve(age,freeze*(reduced?.18f:1f),plate,breath,wave*reaction,wingFold,tailFold,shut,flinch*reaction);
        Paint(bloom,owner.MantleOpen?plate:0,1f-shut,owner.ArcSuppressed?1:0,wave,
            Mathf.Clamp01(owner.PulseRevealRemaining*3f),flinch,reduced);
    }

    void Paint(float threat,float open,float life,float arc,float burst,float reveal,float hit,bool reduced)
    {
        if(SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null)return;
        block??=new MaterialPropertyBlock();
        skin.GetPropertyBlock(block);
        block.SetVector(Status,new Vector4(threat,open,life,arc));
        block.SetVector(Damage,new Vector4(burst*(reduced?.31f:1f),reveal,hit*(reduced?.16f:1f),
            owner && owner.MantleWeakHit?1:0));
        skin.SetPropertyBlock(block);
    }

    static Quaternion Pitch(float angle)=>Quaternion.AngleAxis(angle,Vector3.right);
    static Quaternion Roll(float angle)=>Quaternion.AngleAxis(angle,Vector3.forward);

    // Independent goal transforms are applied in parent-first order. The
    // imported axes are retained so the FBX inverse bind poses stay valid.
    void Solve(float clock,float amplitude,float open,float brace,float kick,float fold,float tuck,float fall,float hurt)
    {
        float phase=clock*3.94f;
        float bob=amplitude*(16f*Mathf.Sin(phase)+3.7f*Mathf.Cos(2.31f*phase));
        var root=new Vector3(0,bob+22f*brace-31f*kick-9f*hurt-455f*fall,
            amplitude*4f*Mathf.Sin(.76f*phase)-1.8f*kick)*Mm;
        var matrix=transform.localToWorldMatrix;
        var frame=transform.rotation;
        void Place(int id,Vector3 delta,Quaternion rot)
        {
            joints[id].SetPositionAndRotation(matrix.MultiplyPoint3x4(root+at[id]+delta),frame*rot*bind[id]);
        }
        var identity=Quaternion.identity;
        Place(0,Vector3.zero,identity);
        var offset=new Vector3(0,2.1f*open,12f*open+7f*brace-4f*hurt)*Mm;
        Place(1,offset,identity);
        center.SetLocalPositionAndRotation(root,identity);
        center.localScale=new Vector3(1f,1f,1f-.193f*tuck);
        orb.SetLocalPositionAndRotation(root+at[1]+offset,identity);
        Place(2,new Vector3(0,3.6f*open,-3f*open)*Mm,Pitch(-6.4f*open-1.9f*brace+3f*fall));
        var jawMotion=Pitch(10.2f*open+3f*brace+2.4f*fall);
        var jawBias=Vector3.down*(2.9f*Mm*open);
        Place(3,jawBias,jawMotion);
        for(int side=0;side<2;side++)
        {
            int i=4+7*side;
            float s=side==0?1f:-1f;
            var rootPalp=at[3]+jawBias+jawMotion*(at[i]-at[3]);
            var motion=jawMotion*Roll(-s*(13.2f*open+6.1f*amplitude*Mathf.Sin(phase+.83f*s)-6f*fall))*
                Pitch(4.2f*amplitude*Mathf.Sin(.83f*phase));
            Place(i,rootPalp-at[i],motion);
            var bead=rootPalp+motion*(at[i+1]-at[i]);
            Place(i+1,bead-at[i+1],motion*Roll(-s*(16f*amplitude*Mathf.Cos(phase-.25f*s)+9f*brace-9f*kick)));
            for(int j=0;j<5;j++)
            {
                Vector4 station=Wing[j];
                float q=(station.x-74f)/671f;
                float ripple=Mathf.Sin(phase-q*1.54f+s*.118f)*amplitude;
                float lift=27f*open+18f*brace-23f*kick;
                float dy=(1f-fold)*((ripple*49f+lift)*(.23f+.77f*q)+open*14f*(1f-q));
                float angle=station.w*fold-(1f-fold)*(3.2f*ripple+1.4f*open-1.1f*hurt);
                float dx=(station.y-station.x)*fold+7.3f*open*(1f-q)*(1f-fold);
                Place(i+2+j,new Vector3(-s*dx,dy+fold*station.z,0)*Mm,Roll(s*angle));
            }
            // Enclose the moving wing, capping the whole oriented box at the
            // physical clearance reported by navigation, including the short side.
            Transform site=side==0?left:right;
            float travel=Mathf.Sin(phase-.761f+s*.118f)*amplitude;
            float flutter=(1f-fold)*(.031f*travel+.025f*open+.012f*brace-.016f*kick);
            float lateral=.41f-.209f*fold;
            float turn=fold*72f-(1f-fold)*travel*3.2f;
            site.SetLocalPositionAndRotation(root+new Vector3(-s*lateral,.035f+flutter-.264f*fold,-.02f),Roll(s*turn));
            float limit=.77f-.36f*fold;
            float wide=.305f*Mathf.Abs(Mathf.Cos(turn*Mathf.Deg2Rad))+.13f*Mathf.Abs(Mathf.Sin(turn*Mathf.Deg2Rad));
            float scale=Mathf.Min(1f,(limit-lateral-.001f)/wide);
            site.localScale=new Vector3(scale,scale,1f);
        }
        for(int j=0;j<5;j++)
        {
            var station=Tail[j];
            float q=(station.x-156f)/542f;
            float ripple=Mathf.Sin(phase-1.5f*q-.87f)*amplitude;
            float dy=q*(1f-tuck)*(ripple*23f-14f*brace+18f*kick+14f*open);
            var shift=new Vector3(0,station.z*tuck+dy,(station.x-station.y)*tuck)*Mm;
            var rot=Pitch(-station.w*tuck+(1f-tuck)*q*(5.8f*ripple+1.7f*kick));
            Place(FirstTail+j,shift,rot);
            if(j==3)
            {
                var pivot=at[FirstTail+j];
                var point=root+pivot+shift+rot*(new Vector3(0,-.046f,-.594f)-pivot);
                fan.SetLocalPositionAndRotation(point,rot);
                // Keep the membrane within the wall plane as it folds vertically.
                float span=.095f*Mathf.Abs((rot*Vector3.up).z)+.108f*Mathf.Abs((rot*Vector3.forward).z);
                float scale=Mathf.Min(1f,(.73f-.32f*tuck+point.z-.001f)/span);
                fan.localScale=new Vector3(1,scale,scale*.108f/.07f);
            }
        }
    }
}

using UnityEngine;

// All coordinates are in the height-matched 900-unit overlay. A portrait or
// narrow window can reduce the corner instruments without shrinking the sight.
internal readonly struct VisorHeader
{
    internal const float ScoreWidth=226f,TaskWidth=334f,HullWidth=434f;
    internal readonly float TaskScale,ScoreScale,HullScale,HullLeft,HullTop,NoticeTop;
    internal VisorHeader(float width,float requested,bool boss)
    {
        float left=Mathf.Clamp(requested,.75f,1.5f);
        float right=Mathf.Min(left,1.16f);
        float hull=Mathf.Clamp(left,.9f,1.12f);
        bool second=boss && width<1050f;
        float needed=TaskWidth*left+ScoreWidth*right+(boss&&!second?HullWidth*hull:0);
        float factor=Mathf.Min(1f,Mathf.Max(.44f,(width-(boss&&!second?128:114))/needed));
        TaskScale=left*factor;
        ScoreScale=right*factor;
        HullScale=second?Mathf.Min(hull,(width-92)/HullWidth):hull*factor;
        float gap=width-HullWidth*HullScale;
        HullLeft=second?gap*.5f:Mathf.Clamp(gap*.5f,64+TaskWidth*TaskScale,gap-64-ScoreWidth*ScoreScale);
        HullTop=second?50+82*TaskScale:34;
        NoticeTop=second?HullTop+61*HullScale+8:48+82*TaskScale;
    }
}

// The same slots drive full, partial and empty tracks. A fractional round is
// never drawn in a firearm or a grenade inventory.
internal static class VisorLogic
{
    internal static string Glyph(KeyCode key)=>key switch
    {
        KeyCode.Clear=>"清除",KeyCode.Pause=>"暂停",KeyCode.Print=>"Prt",KeyCode.SysReq=>"Sys",
        KeyCode.Numlock=>"Num",KeyCode.ScrollLock=>"Scr",KeyCode.Break=>"Brk",
        KeyCode.LeftMeta=>"LCmd",KeyCode.RightMeta=>"RCmd",KeyCode.AltGr=>"AltG",
        KeyCode.LeftWindows=>"LWin",KeyCode.RightWindows=>"RWin",
        KeyCode.Exclaim=>"!",KeyCode.DoubleQuote=>"\"",KeyCode.Dollar=>"$",KeyCode.Percent=>"%",
        KeyCode.Ampersand=>"&",KeyCode.LeftParen=>"(",KeyCode.RightParen=>")",KeyCode.Asterisk=>"*",
        KeyCode.Colon=>":",KeyCode.Greater=>">",KeyCode.Less=>"<",KeyCode.Question=>"?",
        KeyCode.Caret=>"^",KeyCode.Underscore=>"_",KeyCode.LeftCurlyBracket=>"{",
        KeyCode.RightCurlyBracket=>"}",KeyCode.Tilde=>"~",KeyCode.WheelUp=>"滚↑",KeyCode.WheelDown=>"滚↓",
        _=>HeliosUI.Glyph(key)
    };

    internal static string Binding(BindingAction action)
    {
        var code=GameSettings.Current.Binding(action);
        string key=HeliosUI.KeyName(code);
        return key.Length>7?Glyph(code):key;
    }

    internal static float Tick(int index,int capacity,float fraction)=>
        index<0 || index>=capacity ? 0f : Mathf.Clamp01(fraction*capacity-index);

    internal static float SignalKeySize(string key)=>Fit(key,40,20,10);
    internal static float Fit(string text,float width,float preferred,float minimum)
    {
        // The bundled CJK font has full-width Han cells. Reserve extra room
        // for bold text, unknown bindings, arrows and fallback characters.
        if(string.IsNullOrEmpty(text))return preferred;
        float em=0;
        foreach(char c in text)
            em+=c==' '? .32f:c=='/' || c=='·' || c=='.' || c==':'?.42f:
                c>127 || c=='W' || c=='M' || c=='%'?1.03f:
                char.IsUpper(c)?.76f:.63f;
        return Mathf.Clamp(Mathf.Floor((width-3)/Mathf.Max(1f,em)),minimum,preferred);
    }

    internal static float Meter(float remaining,float seconds,bool depleting=false)
    {
        if(!(seconds>0f) || !float.IsFinite(remaining))return 0f;
        float f=Mathf.Clamp01(remaining/seconds);
        return depleting?f:1f-f;
    }

    // Only a confirmed impact can light the reticle. A fresh non-lethal
    // contact immediately supersedes a preceding elimination.
    internal static int Hit(float now,float contact,float eliminated,bool reduced,out float recoil)
    {
        recoil=0;
        if(contact<0 || now<contact)return 0;
        bool kill=eliminated>=contact-.0001f && eliminated<=now;
        float age=now-contact;
        if(age>=(kill?.215f:.15f))return 0;
        if(!reduced)recoil=Mathf.Clamp01(1f-age/.086f);
        return kill?2:1;
    }

    internal static int Urgency(bool ground,bool rush,float progress)=>
        ground?4:rush?3:progress>=.8f?2:1;

    // Keep the current quadrant for three extra degrees on a small turn.
    // Callers pass a prior only for the same uninterrupted warning.
    internal static int Bearing(Vector3 local,int prior)
    {
        float degrees=Mathf.Atan2(local.x,local.z)*Mathf.Rad2Deg;
        return prior>=0 && Mathf.Abs(Mathf.DeltaAngle(prior*90f,degrees))<48f ?
            prior : Mathf.RoundToInt(degrees/90f)&3;
    }

    // Match only the director's standard arrival. Map-specific orders and
    // warning text must pass through untouched, even with a wave prefix.
    internal static bool WaveArrival(string text,int wave,int total)=>
        wave>0 && wave<=total && text==$"第 {wave} 波  /  {total}    敌群接近";

    internal static string RotorStatus(string state,string key,bool help)=>
        help?state+"    "+key+" 切换":state;

    internal static bool ShowLesson(bool hints,bool fighting,bool usingDevice,bool aiming,
        bool handsBusy,bool crowdedSubtitle,bool scheduled)=>
        hints && scheduled && !fighting && !usingDevice && !aiming && !handsBusy && !crowdedSubtitle;
}

internal enum DodgeAxis : byte { Unspecified, Sideways, ForeAft }

// The locked ray and the ram's committed lane are expressed in the operator's
// walking frame. Neither lens offset nor looking uphill changes the move keys.
internal struct DodgeCue
{
    private static readonly string[] Sides={"前方","右侧","身后","左侧"};
    internal DodgeAxis Axis {get;private set;}
    internal string Lock {get;private set;}
    internal string Caption {get;private set;}
    internal string Ram {get;private set;}
    private int bearing;
    private KeyCode first,second;

    internal string Header(DodgeAxis rush)=>rush!=DodgeAxis.Unspecified &&
        Axis!=DodgeAxis.Unspecified && rush!=Axis?"已锁定 · 避开射线":Lock;

    internal void Follow(Vector3 forward,Vector3 towardsSource,GameSettings prefs)
    {
        // Dot onto the same two horizontal axes used by PlayerController.Move.
        Vector3 local=new Vector3(forward.z*towardsSource.x-forward.x*towardsSource.z,0,
            forward.x*towardsSource.x+forward.z*towardsSource.z);
        float x=Mathf.Abs(local.x),z=Mathf.Abs(local.z);
        bool valid=float.IsFinite(x+z) && x+z>.001f;
        int side=valid?VisorLogic.Bearing(local,Lock==null?-1:bearing):-1;
        // A forward step clears |x| of the lane per unit of distance, a
        // sidestep clears |z|. In the crossover band retire a stale direction
        // immediately, but wait for a clear advantage before prescribing one.
        // With x,z positive, |x-z| / (x+z) is tan(distance from 45°).
        const float enter=.05241f,leave=.00873f; // 3° to enter, 0.5° to leave
        float margin=(x+z)*(Axis==DodgeAxis.Unspecified?enter:leave);
        var axis=side<0?DodgeAxis.Unspecified:
            (side&1)==1 && x>z+margin?DodgeAxis.ForeAft:
            (side&1)==0 && z>x+margin?DodgeAxis.Sideways:DodgeAxis.Unspecified;
        bool depth=axis==DodgeAxis.ForeAft;
        bool keys=!prefs.hideHints && axis!=DodgeAxis.Unspecified;
        KeyCode a=keys?prefs.Binding(depth?BindingAction.MoveForward:BindingAction.MoveLeft):KeyCode.None;
        KeyCode b=keys?prefs.Binding(depth?BindingAction.MoveBackward:BindingAction.MoveRight):KeyCode.None;
        if(Lock!=null && side==bearing && axis==Axis && a==first && b==second)return;
        bearing=side;Axis=axis;first=a;second=b;
        string pair="";
        if(keys)
        {
            string one=VisorLogic.Glyph(a),two=VisorLogic.Glyph(b);
            pair=" "+one+(one.Contains("/")||two.Contains("/")?"或":"/")+two;
        }
        Caption=(side>=0?Sides[side]:"")+"吊运机锁定";
        Lock=(depth?"前后移动":axis==DodgeAxis.Sideways?"立即横移":"避开射线")+pair;
        Ram=(depth?"冲撞 · 前后移动":axis==DodgeAxis.Sideways?"冲撞 · 横移":"冲撞 · 避开路线")+pair;
    }
}

using UnityEngine;
using UnityEngine.UIElements;
using static HudInk;

public sealed partial class HUDController
{
    private void PaintTask(MeshGenerationContext ctx)
    {
        Shade(ctx,-99,-57,534,188,.70f,.17f,.24f);
        if(!mission)return;
        var p=ctx.painter2D;
        var kind=MissionSession.Mode;
        bool area=kind==ArenaMode.Control;
        var primary=area && mission.Contested?DangerInk:Orange;
        if(area)
        {
            Diamond(p,17,48,15,primary,2.5f);
            Diamond(p,17,48,7,primary,2f);
            Bar(p,16,31,2,8,primary);
            Bar(p,16,57,2,8,primary);
            Bar(p,-1,47,8,2,primary);
            Bar(p,27,47,8,2,primary);
            Bar(p,0,74,322,6,Negative);
            Bar(p,0,75,322,4,Edge);
            Bar(p,0,75,322*mission.Capture,4,mission.Contested?DangerInk:Cyan);
            for(int i=0;i<3;i++)
            {
                bool done=(mask&(1<<i))!=0;
                float x=220+36*i;
                Bar(p,x+3,26,22,3,Negative);
                Bar(p,x+3,26,22,2,done?Cyan:i==mission.ActiveArea?primary:Edge);
            }
            return;
        }
        bool surge=kind==ArenaMode.Survival;
        if(surge)
        {
            for(int row=0;row<3;row++)
            {
                float y=36+row*9;
                Stroke(p,2,y+7,17,y,row==0?Ice:primary,3f);
                Stroke(p,17,y,32,y+7,row==0?Ice:primary,3f);
            }
        }
        else
        {
            for(int i=0;i<4;i++)
                Arc(p,17,48,13,i*Mathf.PI*.5f+.22f,1.13f,primary,2.7f);
            Bar(p,15,46,4,4,Ice);
            for(int s=-1;s<=1;s+=2)
            {
                Stroke(p,17+8*s,48,17+18*s,48,primary,2.2f);
                Stroke(p,17,48+8*s,17,48+18*s,primary,2.2f);
            }
        }
        int count=surge?ArenaRules.Waves:mission.DisabledEnemies+mission.EnemiesLeft;
        if(count<1 || count>24)return;
        int doneCount=surge?mission.WavesCleared:mission.DisabledEnemies;
        float step=319f/count;
        for(int i=0;i<count;i++)
        {
            bool ongoing=surge && i==mission.Wave-1 && !mission.Resting;
            var tint=i<doneCount?Cyan:ongoing?Orange:Edge;
            Slat(p,step*i,74,step-3.5f,6,2.5f,Negative);
            Slat(p,step*i,75,step-3.5f,4,2.5f,tint);
        }
    }

    private void PaintHealth(MeshGenerationContext ctx)
    {
        Shade(ctx,-104,-41,631,174,.76f,.18f,.19f);
        var p=ctx.painter2D;
        var tint=hp<=30?DangerInk:Ice;
        var sign=hp<=30?tint:Cyan;
        Bar(p,-1,21,27,10,Negative);
        Bar(p,7,13,11,26,Negative);
        Bar(p,0,22,25,8,sign);
        Bar(p,9,14,7,24,sign);
        if(hp<=30)
        {
            Stroke(p,1,12,12,6,sign,2.1f);
            Stroke(p,12,6,24,12,sign,2.1f);
        }
        float trace=damageTail;
        for(int i=0;i<5;i++)
        {
            float x=i*43;
            Slat(p,x-1,54,41,13,4,Negative);
            Slat(p,x,55,39,10,4,Edge);
            if(trace>healthRatio)Slat(p,x,55,39*VisorLogic.Tick(i,5,trace),10,4,DangerInk);
            Slat(p,x,55,39*VisorLogic.Tick(i,5,healthRatio),10,4,tint);
        }
    }

    private void PaintPulse(MeshGenerationContext ctx)
    {
        var p=ctx.painter2D;
        Arc(p,31,36,23,-Mathf.PI*.5f,Mathf.PI*2,Negative,7);
        Arc(p,31,36,23,-Mathf.PI*.5f,Mathf.PI*2,Edge,3);
        Arc(p,31,36,23,-Mathf.PI*.5f,Mathf.PI*2*pulseRatio,remaining>0?Muted:Cyan,3.5f);
        for(int side=-1;side<=1;side+=2)
        {
            float start=side>0?-.40f:Mathf.PI-.40f;
            Arc(p,31,36,29,start,.80f,remaining==0?Cyan:Edge,2);
        }
    }

    // Low-detail recognition marks retain the different well, drum and optic silhouettes.
    private static readonly Vector2[] Carbine=
    {
        new(0,16),new(6,13),new(23,14),new(30,10),new(42,10),new(42,8),
        new(47,8),new(47,2),new(54,2),new(55,8),new(59,8),new(59,10),new(76,10),
        new(80,12),new(106,12),new(106,15),new(114,15),new(114,13),new(124,13),
        new(124,20),new(114,20),new(114,18),new(106,18),new(105,22),new(76,22),
        new(72,26),new(65,26),new(67,39),new(54,39),new(53,25),new(38,23),new(34,36),
        new(25,36),new(29,22),new(19,22),new(5,29),new(0,29)
    };
    private static readonly Vector2[] Scatter=
    {
        new(0,13),new(23,12),new(34,8),new(38,8),new(38,2),new(47,2),new(47,8),
        new(69,8),new(74,10),new(97,10),new(97,7),new(111,7),new(111,10),new(123,10),
        new(123,23),new(112,23),new(112,25),new(97,25),new(97,22),new(88,22),new(88,25),
        new(80,30),new(74,30),new(74,22),new(63,22),new(65,29),new(62,36),new(56,41),new(48,41),
        new(42,36),new(39,28),new(41,23),new(34,23),new(29,37),new(20,37),new(24,23),
        new(6,29),new(0,29)
    };

    private static readonly Vector2[] Magnetic={
        new(0,17),new(5,11),new(27,11),new(35,8),new(45,8),new(46,1),new(56,1),new(56,9),
        new(75,9),new(80,12),new(122,12),new(126,16),new(126,22),new(122,26),new(81,26),new(72,29),
        new(67,29),new(67,40),new(53,40),new(51,28),new(35,24),new(30,37),new(19,37),new(23,24),new(0,29)
    };

    private void PaintHammer(Painter2D p)
    {
        // Profile of the D8 laid across the legend. The ring mirrors the
        // live gauge and the lower strip tracks recovery between light cuts.
        Stroke(p,46,29,108,29,Negative,13);
        Stroke(p,46,28,108,28,Ice,9);
        for(int i=0;i<6;i++)Stroke(p,70+5*i,23,72+5*i,33,Negative,1.6f);
        Bar(p,106,21,8,14,Ice);
        Bar(p,108,24,3,8,Negative);
        Bar(p,24,5,19,46,Negative);
        Bar(p,25,6,17,44,Ice);
        Bar(p,21,4,25,8,Ice);
        Bar(p,23,44,21,6,Ice);
        for(int i=0;i<2;i++)Stroke(p,24,13+3*i,43,13+3*i,Negative,1.6f);
        Arc(p,34,29,11,0,Mathf.PI*2,Negative,6);
        Arc(p,34,28,11,0,Mathf.PI*2,Ice,3);
        Arc(p,34,28,7.7f,0,Mathf.PI*2,Negative,4);
        for(int i=0;i<3;i++)Arc(p,34,28,7.7f,-1.3f+2.094f*i,1.53f,Cyan,2.4f);
        bool loaded=maulAction==D8Action.Step.Wind || maulAction==D8Action.Step.Plunge;
        if(!loaded && maulMeter<=0)return;
        Bar(p,136,69,144,8,Negative);
        Bar(p,137,70,142,6,Edge);
        Bar(p,137,70,142*maulMeter,6,loaded?Cyan:Orange);
    }

    private void PaintArmory(MeshGenerationContext ctx)
    {
        Shade(ctx,-65,-83,470,242,.75f,.13f,.21f);
        var p=ctx.painter2D;
        if(!weapon)return;
        if(maulSelected){PaintHammer(p);return;}
        var points=slot==2?Magnetic:weapon.PresentedProfile.Heavy?Scatter:Carbine;
        Shape(p,points,new Vector2(7,12),.86f,Negative,Negative,5.3f);
        Shape(p,points,new Vector2(7,12),.86f,Ink,Ice,2.5f);
        Stroke(p,11,28,30,28,Muted,2);
        Stroke(p,34,25,46,25,Ice,2);
        if(slot==2)
        {
            Stroke(p,78,28,111,28,Cyan,2.4f);
            for(int i=0;i<4;i++)Stroke(p,62+i*4,22,59+i*4,32,Cyan,1.55f);
        }
        else if(weapon.PresentedProfile.Heavy)
        {
            Arc(p,52,38,5.8f,0,2*Mathf.PI,Orange,2.2f);
            for(int i=0;i<3;i++)Stroke(p,74+i*5,24,72+i*5,29,Ice,2.1f);
            Stroke(p,91,25,109,25,Muted,1.8f);
        }
        else
        {
            Stroke(p,58,36,59,42,Cyan,2.2f);
            Stroke(p,74,26,95,26,Cyan,2.7f);
            Stroke(p,48,25,64,25,Ice,2.2f);
        }
        Stroke(p,215,53,222,23,Muted,2f);
        int amount=weapon.PresentedProfile.capacity;
        if(amount<=0)return;
        bool dense=amount>15;
        int groups=dense?(amount-1)/5:0;
        float step=(146f-2.3f*groups)/amount;
        Bar(p,134,68,148,10,Negative);
        for(int i=0;i<amount;i++)
        {
            float x=135+i*step+(dense?i/5*2.3f:0);
            var tint=i<ammo?needReload?Orange:Ice:Edge;
            Bar(p,x,69,step-(dense?1.22f:2.5f),8,tint);
        }
        if(activeReload)Bar(p,135,80,146*reloadProgress,3f,Cyan);
    }
}

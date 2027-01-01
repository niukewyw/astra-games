Shader "Iron Tide/Bluewater life"
{
    Properties
    {
        _Creature ("Radius, phase, water depth, yaw",Vector) = (1,0,0,0)
    }
    SubShader
    {
        Tags { "Queue"="Transparent-10" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Pass
        {
            ZWrite Off Cull Back Blend SrcAlpha OneMinusSrcAlpha
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            float4 _Creature;
            float _BathyalTime;
            struct InData
            {
                float4 vertex:POSITION;
                float3 normal:NORMAL;
                float2 region:TEXCOORD0;
                float2 station:TEXCOORD1;
                float2 phase:TEXCOORD2;
            };
            struct Vary
            {
                float4 pos:SV_POSITION;
                float3 n:TEXCOORD0;
                float3 view:TEXCOORD1;
                float4 organ:TEXCOORD2;
                float4 skin:TEXCOORD3;
            };
            Vary vert(InData v)
            {
                Vary o;
                float3 centre=mul(unity_ObjectToWorld,float4(0,0,0,1)).xyz;
                float3 p=mul(unity_ObjectToWorld,v.vertex).xyz-centre;
                float scale=max(.001,_Creature.x);
                float3 q=p/scale;
                float phase=_Creature.y*6.283185;
                float stepTime=_BathyalTime;
                float part=v.region.x;
                float fin=v.phase.y;
                float seed=v.region.y*6.283185;
                float2 flow=float2(cos(_Creature.w),-sin(_Creature.w));
                float2 side=float2(-flow.y,flow.x);
                float a=stepTime*(1.983-.073*scale)+phase;
                float b=a-fin*3.38;
                float w=sin(a);
                if(part<3.5)
                {
                    // Short muscular contraction, longer relaxation. Momentum
                    // reaches the skirt first, then the trailing tentacles.
                    float contract=pow(.5+.5*sin(b),2.);
                    float skirt=saturate(.691-q.y*1.1)*(1.-fin*.97);
                    q.xz*=1.-skirt*(contract-.37)*.171;
                    q.y+=(.47-q.y)*.132*(contract-.27)*(1.-fin);
                    if(part>1.5)
                    {
                        float lag=fin*fin;
                        q.xz+=side*(.049*sin(2.2*b+seed)+.223*sin(1.181*b+seed))*fin;
                        q.xz+=flow*((.14*sin(b+.411)+.18*sin(.517*b+seed))*lag);
                        q.y+=.101*sin(1.647*b+seed)*fin;
                    }
                    q.y+=.131*sin(a-.581)+.241*(sin(stepTime*.287+phase)-sin(phase));
                    q.xz+=flow*.431*(cos(stepTime*.178+phase)-cos(phase));
                }
                else
                {
                    // Each fish follows the current under its own tail beat.
                    float beat=stepTime*(9.82+sin(seed))+seed;
                    q.xz+=side*(sin(beat-2.41*fin)*.091*fin+.147*sin(.326*beat));
                    q.y+=.131*sin(1.243*stepTime+seed)+.091*cos(.597*stepTime+seed);
                    q.xz+=flow*.231*sin(.33*beat);
                    q.xz+=flow*6.198*(sin(stepTime*.117+phase)-sin(phase));
                    q.y+=.545*(cos(.316*stepTime+phase)-cos(phase));
                }
                float3 world=centre+q*scale;
                o.pos=UnityWorldToClipPos(world);
                o.view=_WorldSpaceCameraPos-world;
                o.n=UnityObjectToWorldNormal(v.normal);
                o.organ=float4(v.region,v.station);
                o.skin=float4(dot(q.xz,flow),dot(q.xz,side),w,fin);
                return o;
            }
            half4 frag(Vary i):SV_Target
            {
                float3 n=normalize(i.n);
                float3 ray=normalize(i.view);
                float part=i.organ.x;
                half facing=saturate(dot(n,ray));
                half rim=pow(1.-facing,2.1);
                half direct=saturate(.36+n.y*.62-n.x*.397);
                half flare=pow(saturate(dot(n,normalize(ray+float3(-.411,.729,.458)))),22.);
                float seed=6.283185*i.organ.y;
                float u=i.organ.z;
                float h=i.organ.w;
                float fade=smoothstep(36.,107.,length(i.view))*.361+_Creature.z*.139;
                half4 c;
                if(part<.5)
                {
                    float radial=atan2(i.skin.x,i.skin.y);
                    float rib=abs(sin(radial*8.+sin(u*7.+i.skin.z)*.306));
                    float vein=1.-smoothstep(.019,.195+fwidth(rib),rib);
                    float centre=exp2(-u*u*3.);
                    float band=exp2(-abs(h-.435)*17.);
                    half3 dome=lerp(half3(1.,.385,.167),half3(1.031,.72,.919),smoothstep(.041,.51,direct));
                    dome=lerp(dome,half3(1.23,.661,.332),saturate(centre*.784+band*.712+vein*.406));
                    c=half4(dome+rim*.381+flare*.31+vein*.19,saturate(.51+rim*.567+.218*vein+.219*band+.232*centre));
                }
                else if(part<1.5)
                {
                    c=half4(half3(2.07,.791,.386)+.177*direct,.931);
                }
                else if(part<3.5)
                {
                    float longStrand=step(2.51,part);
                    half3 silk=lerp(half3(1.566,.621,.294),half3(1.101,.844,.662),saturate(u+longStrand*.269));
                    c=half4(silk+rim*.222+direct*.136,(.906-.374*longStrand)*saturate(1.193-u*.856));
                }
                else
                {
                    float flash=.182+.818*pow(saturate(.5+.5*sin(_BathyalTime*2.1+seed)),3.52);
                    half3 scale=lerp(half3(.061,.392,.509),half3(.357,.651,.758),direct);
                    c=half4(scale+.246*flash*direct+flare*.511,.807);
                }
                c.rgb=lerp(c.rgb,half3(.082,.557,.668),fade);
                return c;
            }
            ENDCG
        }
    }
}

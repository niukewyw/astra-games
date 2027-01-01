Shader "Iron Tide/Stratus pressure globe"
{
    Properties
    {
        [NoScaleOffset] _Veil ("Plasma turbulence",2D) = "gray" {}
        _Flux ("Charge",Float) = 0
        _Phase ("Orbital drift",Float) = 0
        _Surge ("Discharge",Float) = 0
        _Sink ("Recovery",Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Geometry+3" "RenderType"="Opaque" }
        Pass
        {
            Name "Optical core"
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _Veil;
            half _Flux,_Surge,_Sink;
            float _Phase;
            struct Vary
            {
                float4 pos:SV_POSITION;
                float3 dir:TEXCOORD0;
                float3 normal:TEXCOORD1;
            };
            Vary vert(appdata_base v)
            {
                Vary o;
                o.pos=UnityObjectToClipPos(v.vertex);
                o.dir=WorldSpaceViewDir(v.vertex);
                o.normal=UnityObjectToWorldNormal(v.normal);
                return o;
            }
            float3 orbit(float3 q,float a)
            {
                float sn,cs;
                sincos(a,sn,cs);
                return float3(q.x*cs+q.z*sn,q.y,q.z*cs-q.x*sn);
            }
            half4 frag(Vary i):SV_Target
            {
                float3 ray=normalize(-i.dir);
                float3 n=normalize(i.normal);
                float ct=saturate(-dot(ray,n));
                float3 refracted=refract(ray,n,.813);
                float3 bounce=reflect(ray,n);
                float L=dot(-refracted,n)*2.;
                float gain=.417+.678*_Flux+.94*_Surge-.52*_Sink;
                float band=0.,fog=0.,spark=0.;
                [unroll(5)] for(int j=0;j<5;++j)
                {
                    float3 q=n+refracted*(L*((j+.41)*.2));
                    q=orbit(q,.47*_Phase+q.y*1.071);
                    float2 uv=q.xy+q.z*float2(.21,-.391);
                    uv.y+=.179*sin(3.976*q.x+q.z+.606*_Phase);
                    half4 fine=tex2D(_Veil,uv*.292+float2(.043,-.064)*_Phase);
                    half4 field=tex2D(_Veil,uv*.197+fine.rg*.033);
                    float drift=field.g*.746+fine.g*.167+field.r*.096;
                    float stroke=q.y+q.x*.249+(drift-.49)*.716+.133*cos(q.z*7.8+_Phase);
                    float wall=abs(stroke-.213*cos(q.x*7.+_Phase));
                    band+=exp2(-wall*11.)*.414;
                    fog+=smoothstep(.417,.711,drift)*.253;
                    spark+=exp2(-wall*91.)*(.49+fine.g)+smoothstep(.746,.919,fine.r)*.192;
                }
                float rim=1.-ct;
                float3 light=normalize(float3(1.14,.92,-.51));
                float gleam=pow(saturate(dot(bounce,light)),97.);
                float strip=exp2(-67.*abs(n.y-.712+.189*n.x))*saturate(-n.x+.7);
                float3 base=lerp(float3(.034,.15,.169),float3(.236,.555,.604),saturate(fog+n.y*.271));
                base+=float3(.058,.127,.156)*saturate(.261-bounce.y)*.51;
                float frost=saturate(.18+2.81*(fog-.293));
                base+=lerp(float3(.018,.012,.019),float3(.064,.069,.081),frost);
                base+=float3(.073,.118,.143)*max(0.,bounce.y)*min(1.,ct*2.829);
                float3 stream=float3(.296,.912,.914)*(band+.117*fog)+float3(.821,.923,.981)*spark;
                float3 glass=float3(.634,.964,1.13)*(pow(rim,2.8)*1.32+.211*rim+strip*.59)+gleam*1.18;
                float3 core=base+stream*(gain*1.211)+glass*.923+float3(.36,.58,.616)*_Surge;
                core=lerp(core,lerp(float3(.112,.034,.014),float3(.965,.349,.078),saturate(.114+band*2.+rim+spark)),_Sink*.868);
                core+=float3(.648,.812,.882)*exp2(-72.*abs(ct-.249));
                float D=smoothstep(.78,1.8,max(max(core.x,core.y),core.z));
                core=lerp(core,.814+.222*saturate((core-.713)*1.5),D*.867);
                return half4(core,1.);
            }
            ENDCG
        }
        Pass
        {
            Name "Outer air"
            Blend One One
            ZWrite Off
            Cull Front
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            half _Flux,_Surge,_Sink;
            struct Vary { float4 p:SV_POSITION; float3 n:TEXCOORD0; float3 v:TEXCOORD1; };
            Vary vert(appdata_base v)
            {
                Vary o;v.vertex.xyz*=1.233;
                o.p=UnityObjectToClipPos(v.vertex);
                o.n=UnityObjectToWorldNormal(v.normal);o.v=WorldSpaceViewDir(v.vertex);
                return o;
            }
            half4 frag(Vary i):SV_Target
            {
                float d=1.233*length(cross(normalize(i.n),normalize(i.v)));
                float fall=exp2(-max(0.,d-1.)*22.)*smoothstep(1.233,1.05,d);
                return half4(lerp(half3(.118,.32,.391),half3(.472,.212,.037),_Sink)*fall*(.662+_Flux+_Surge),0.);
            }
            ENDCG
        }
    }
}

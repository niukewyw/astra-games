Shader "Hidden/Iron Tide/Outgas"
{
    Properties
    {
        _Phase("Age, ignition, smoke, swirl",Vector)=(0,1,1,0)
        _Plasma("Gas tint",Color)=(1,1,1,1)
    }
    SubShader
    {
        Tags { "Queue"="Transparent+3" "RenderType"="Transparent" "IgnoreProjector"="True" "DisableBatching"="True" }
        Pass
        {
            ZWrite Off Cull Off ZTest LEqual
            Blend One OneMinusSrcAlpha
            ColorMask RGB
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex emit
            #pragma fragment smoulder
            #include "UnityCG.cginc"
            UNITY_DECLARE_DEPTH_TEXTURE(_CameraDepthTexture);
            float4 _Phase;
            half4 _Plasma;
            struct Sample
            {
                float4 clipPos:SV_POSITION;
                float2 local:TEXCOORD0;
                float4 screen:TEXCOORD1;
                float depth:TEXCOORD2;
            };
            Sample emit(float4 v:POSITION)
            {
                Sample o;
                o.clipPos=UnityObjectToClipPos(v);
                o.local=v.xy;
                o.screen=ComputeScreenPos(o.clipPos);
                o.depth=-UnityObjectToViewPos(v).z;
                return o;
            }
            float hash2(float2 v)
            {
                float3 p=frac(v.xyx*float3(.1031,.1173,.1039));
                p+=dot(p,p.zyx+19.19);
                return frac((p.x+p.y)*p.z);
            }
            float value(float2 v)
            {
                float2 i=floor(v),q=frac(v);
                q=q*q*(3-2*q);
                return lerp(lerp(hash2(i),hash2(i+float2(1,0)),q.x),
                            lerp(hash2(i+float2(0,1)),hash2(i+1),q.x),q.y);
            }
            half4 smoulder(Sample i):SV_Target
            {
                float2 q=i.local;
                float r=dot(q,q);
                clip(.937-r);
                float separation=LinearEyeDepth(SAMPLE_DEPTH_TEXTURE_PROJ(_CameraDepthTexture,UNITY_PROJ_COORD(i.screen)))-i.depth;
                float visibility=lerp(1.0,smoothstep(.0,.052,separation),_Plasma.a);
                float2 p=q*(2.61-_Phase.x*.7)+float2(_Phase.w,.65*_Phase.w-_Phase.x*.81);
                const float2x2 rot=float2x2(1.55,1.46,-1.46,1.55);
                float g=value(p);
                p=mul(rot,p)+float2(g,_Phase.x);
                float t=value(p);
                p=mul(rot,p)-_Phase.x;
                float f=.50*g+.31*t+.14*value(p)+.05*value(mul(rot,p)+.8*t);
                float envelope=saturate(1-r*1.08);
                float haze=smoothstep(.23,.79,f+.09-r*.18)*envelope*envelope;
                float b=saturate((f-.14)*1.54);
                float heat=exp2(-r*8.5)*(.09+b*1.2);
                float blaze=exp2(-r*32);
                half alpha=haze*_Phase.z;
                half3 smoke=lerp(half3(.238,.221,.197),half3(.60,.636,.66),f);
                half3 plasma=(_Plasma.rgb*(heat+.22*envelope*envelope*envelope)+half3(1,.962,.837)*blaze)*_Phase.y;
                return half4(smoke*alpha+plasma, saturate(alpha+heat*.48*_Phase.y))*visibility;
            }
            ENDCG
        }
    }
    Fallback Off
}

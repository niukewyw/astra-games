Shader "Hidden/Iron Tide/ImpactScar"
{
    Properties { _Age ("Time since impact and distance fade",Vector)=(0,1,0,0) }
    SubShader
    {
        Tags { "Queue"="Transparent-60" "RenderType"="Transparent" "DisableBatching"="True" "IgnoreProjector"="True" }
        Pass
        {
            Cull Front ZWrite Off ZTest Always
            Blend One OneMinusSrcAlpha
            ColorMask RGB
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex sleeve
            #pragma fragment impact
            #include "UnityCG.cginc"
            UNITY_DECLARE_DEPTH_TEXTURE(_CameraDepthTexture);
            float4 _Age;
            struct Varying
            {
                float4 vertex:SV_POSITION;
                float4 screen:TEXCOORD0;
                float3 edge:TEXCOORD1;
                float3 origin:TEXCOORD2;
                float eye:TEXCOORD3;
            };
            Varying sleeve(float4 v:POSITION)
            {
                Varying o;
                o.vertex=UnityObjectToClipPos(v);
                o.screen=ComputeScreenPos(o.vertex);
                o.edge=v.xyz;
                o.origin=mul(unity_WorldToObject,float4(_WorldSpaceCameraPos,1)).xyz;
                o.eye=-UnityObjectToViewPos(v).z;
                return o;
            }
            float hash2(float2 p)
            {
                float3 q=frac(p.xyx*float3(.12,.103,.089));
                q+=dot(q,q.zyx+34.53);
                return frac((q.x+q.y)*q.z);
            }
            float grit(float2 p)
            {
                float2 i=floor(p),f=frac(p);
                f=f*f*(3-2*f);
                return lerp(lerp(hash2(i),hash2(i+float2(1,0)),f.x),
                            lerp(hash2(i+float2(0,1)),hash2(i+1),f.x),f.y);
            }
            half4 impact(Varying i):SV_Target
            {
                float depth=LinearEyeDepth(SAMPLE_DEPTH_TEXTURE_PROJ(_CameraDepthTexture,UNITY_PROJ_COORD(i.screen)));
                float3 at=lerp(i.origin,i.edge,depth/max(.001,i.eye));
                float2 p=at.xy;
                float r=length(p);
                float fw=min(.18,max(.009,fwidth(r)*.47));
                clip(min(.95-r,1-abs(at.z)));
                float edge=1-smoothstep(.90,1,abs(at.z));
                float seed=_Age.z;
                float crystal=grit(p*(19+6*seed)+13+seed*17);
                float brushed=grit(p*8+seed*12);
                float angle=atan2(p.x+.00001,p.y+.00001);
                float streak=saturate(.5+.49*sin(angle*13+brushed*3.2)+.24*cos(angle*23));
                float d=r+.045*(crystal-.5)+.113*(brushed-.5)+.032*sin(5*angle);
                float pit=1-smoothstep(.173-fw,.184+fw,d);
                float ridge=1-smoothstep(.032,.078+fw,abs(d-.242));
                float soot=1-smoothstep(.19,.69+.25*seed,d+.095*(brushed-.48));
                float scale=streak*streak*streak*smoothstep(.23,.29,d)*(1-smoothstep(.34,.81,d));
                float light=saturate(.62+p.y-p.x);
                float heat=exp2(-_Age.x*lerp(8,19,seed))*(1.07-.26*seed);
                float alpha=saturate(pit+.85*ridge+.67*soot+.49*scale);
                half3 col=half3(.054,.048,.042)*(1-pit*.62);
                col+=half3(.59,.52,.44)*ridge*(.21+.58*light)*(.31+.95*crystal);
                col+=half3(.57,.55,.52)*scale*(.23+.63*crystal);
                col+=half3(1.24,.41,.105)*heat*(ridge+.52*pit+.32*scale);
                float fade=edge*_Age.y*(1-smoothstep(.78,.93,r));
                return half4(col*alpha*fade,alpha*fade);
            }
            ENDCG
        }
    }
    Fallback Off
}

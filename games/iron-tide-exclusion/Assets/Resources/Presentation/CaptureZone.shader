Shader "Iron Tide/Command circle"
{
    Properties { _Status("fraction occupancy blocked time", Vector)=(0,0,0,0) }
    SubShader
    {
        Tags { "Queue"="Transparent+4" "RenderType"="Transparent" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off Cull Off Offset -1,-1
        Pass
        {
            CGPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 3.0
            #include "UnityCG.cginc"
            struct Data { float4 pos:SV_POSITION; float3 coord:TEXCOORD0; };
            float4 _Status;
            Data Vert(float4 p:POSITION)
            {
                Data o;
                o.pos=UnityObjectToClipPos(p);
                o.coord=p.xyz;
                return o;
            }
            half4 Frag(Data i):SV_Target
            {
                float r=length(i.coord.xz);
                float a=frac(atan2(i.coord.x,i.coord.z)*.15915494+1);
                float led=step(.13,frac(a*48));
                float uplink=step(a,_Status.x)*led;
                float edge=smoothstep(3.38,3.4,r);
                float band=smoothstep(3.15,3.17,r)-smoothstep(3.27,3.29,r);
                float tick=step(.85,frac(a*16))*step(3.05,r);
                float light=.78+.16*sin(_Status.w*3.7);
                float alpha=.065*smoothstep(.6,.84,r)+edge*light+band*led*(.28+uplink*.56)+tick*.35;
                if(i.coord.y>.001)
                {
                    float h=saturate(i.coord.y/.54);
                    alpha=pow(1-h,3)*.37+step(.95,frac(a*16))*(1-h)*.73;
                }
                float3 neutral=lerp(float3(.07,.74,1),float3(.08,1,.6),_Status.y);
                float3 rgb=lerp(neutral,float3(1,.21,.055),_Status.z);
                rgb+=uplink*band*.68+edge*.14;
                return half4(rgb,saturate(alpha));
            }
            ENDCG
        }
    }
}

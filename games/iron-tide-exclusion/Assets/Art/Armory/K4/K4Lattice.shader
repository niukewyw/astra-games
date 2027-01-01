Shader "Iron Tide/K4 circulating field"
{
    Properties
    {
        _Charge ("Field tint",Color)=(.008,1,.906,1)
        _Discharge("Discharge",Range(0,1))=0
        [HideInInspector] _Unit ("Metric radius",Float)=1
    }
    SubShader
    {
        Tags {"Queue"="Transparent+5" "RenderType"="Transparent" "IgnoreProjector"="True" "DisableBatching"="True"}
        LOD 175
        ZWrite Off
        ZTest LEqual
        Cull Back
        CGINCLUDE
        #include "UnityCG.cginc"
        float _Unit;
        half4 _Charge;
        half _Discharge;
        struct Interpolators
        {
            float4 vertex : SV_POSITION;
            float2 uv : TEXCOORD0;
            float3 normal : TEXCOORD1;
            float3 look : TEXCOORD2;
        };
        Interpolators field(appdata_base v,float offset)
        {
            Interpolators o;
            float4 p=v.vertex+float4(v.normal*(offset/_Unit),0);
            o.vertex=UnityObjectToClipPos(p);
            o.uv=v.texcoord.xy;
            o.look=WorldSpaceViewDir(p);
            o.normal=UnityObjectToWorldNormal(v.normal);
            return o;
        }
        float facing(Interpolators i){return saturate(dot(normalize(i.normal),normalize(i.look)));}
        ENDCG
        Pass
        {
            Name "Plasma"
            Blend One OneMinusSrcAlpha
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex shell
            #pragma fragment plasma
            Interpolators shell(appdata_base v){return field(v,0);}
            // Both coordinates are angular. Integer windings produce no seam along either loop.
            half4 plasma(Interpolators i):SV_Target
            {
                float2 angle=i.uv*6.283185307;
                float t=_Time.y;
                float a=angle.x+.59*t,b=angle.y+.36*t;
                float wave=.59*sin(7*a+3*b+1.7*t)+.34*sin(13*a-2*b-4*t)+.14*sin(33*a+3*b+1.7*t)+.08*sin(67*a-7*b);
                float thread=abs(sin(7*b+2*a+3*wave));
                float alt=abs(sin(5*b-3*a-wave*4.3+2*t));
                float bandwidth=fwidth(b)+fwidth(a)*5;
                half attenuation=1-smoothstep(.22,1.26,bandwidth);
                half current=pow(saturate(1-thread),4)*.91+pow(saturate(1-alt),6)*.46;
                current=lerp(.12h,current,attenuation);
                half rim=pow(1-facing(i),2.23);
                half flow=.28h+.089h*sin(9*a-wave)*attenuation+current;
                half energy=.12h+flow*.93h+rim*2.1h+_Discharge*.62h;
                half3 col=_Charge.rgb*energy+half3(.67,.94,1)*(.61h*current+rim*1.9h+_Discharge*.28h);
                return half4(col,saturate(.38+rim*.58+current*.45));
            }
            ENDCG
        }
        Pass
        {
            Name "Penumbra"
            Blend One One
            CGPROGRAM
            #pragma vertex envelope
            #pragma fragment surround
            Interpolators envelope(appdata_base v){return field(v,.011);}
            half4 surround(Interpolators i):SV_Target
            {
                half fade=pow(facing(i),3);
                return half4(_Charge.rgb*fade*(.124h+_Discharge*.27h),0);
            }
            ENDCG
        }
    }
}

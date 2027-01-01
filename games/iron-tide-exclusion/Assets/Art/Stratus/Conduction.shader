Shader "Iron Tide/Stratus conduction"
{
    Properties
    {
        _Glow ("Radiance",Color) = (.06,.87,1.,1.)
    }
    SubShader
    {
        Tags { "Queue"="Transparent+15" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Pass
        {
            Cull Off ZWrite Off ZTest LEqual
            Blend SrcAlpha OneMinusSrcAlpha
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            half4 _Glow;
            struct Vertex { float4 p:POSITION; half4 tint:COLOR; float2 uv:TEXCOORD0; };
            struct Vary { float4 p:SV_POSITION; half4 tint:COLOR; float2 uv:TEXCOORD0; };
            Vary vert(Vertex v)
            {
                Vary o;
                o.p=UnityObjectToClipPos(v.p);
                o.tint=v.tint;
                o.uv=v.uv;
                return o;
            }
            half4 frag(Vary i):SV_Target
            {
                half r=abs(i.uv.y*2.-1.);
                half width=min(.31,max(.059,fwidth(r)));
                half wire=1.-smoothstep(.143-width*.5,.143+width*.5,r);
                half halo=exp2(-r*r*4.6);
                half envelope=1.-smoothstep(.541,1.,r);
                half3 haze=lerp(half3(.023,.191,.311),_Glow.rgb,smoothstep(.281,.919,halo));
                half3 tint=lerp(haze,half3(.941,1.,1.),wire);
                return half4(tint*i.tint.rgb,envelope*min(1.,.632+halo)*i.tint.a);
            }
            ENDCG
        }
    }
}

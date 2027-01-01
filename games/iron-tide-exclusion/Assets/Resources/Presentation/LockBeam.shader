Shader "Hidden/Iron Tide/LockBeam"
{
    SubShader
    {
        Tags {"Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True"}
        Cull Off ZWrite Off ZTest LEqual
        Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            struct vertex
            {
                float4 pos:POSITION;
                float2 uv:TEXCOORD0;
                fixed4 color:COLOR;
            };
            struct varyingBeam
            {
                float4 pos:SV_POSITION;
                float2 uv:TEXCOORD0;
                float depth:TEXCOORD1;
                fixed4 color:COLOR;
            };
            varyingBeam vert(vertex v)
            {
                varyingBeam o;
                o.pos=UnityObjectToClipPos(v.pos);
                o.uv=v.uv;
                o.color=v.color;
                o.depth=-UnityObjectToViewPos(v.pos).z;
                return o;
            }
            half4 frag(varyingBeam v):SV_Target
            {
                // A near-camera ribbon can fill dozens of pixels. Measure its width on
                // screen and bound the luminous core, retaining a translucent outer halo.
                float d=abs(v.uv.y-.5);
                float px=d/max(0.00005,fwidth(v.uv.y));
                half centre=1-smoothstep(.25,1.42,px);
                half halo=exp2(-.235*px*px);
                half edge=1-smoothstep(.25,.5,d);
                half fade=smoothstep(.65,2.15,v.depth);
                half intensity=(centre*.75+halo*.36)*edge*fade;
                half3 tint=lerp(v.color.rgb,half3(1,.83,.54),centre*.41);
                return half4(tint, saturate(v.color.a*intensity));
            }
            ENDCG
        }
    }
}

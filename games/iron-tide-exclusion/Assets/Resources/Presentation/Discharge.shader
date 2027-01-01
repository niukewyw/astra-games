Shader "Hidden/Iron Tide/Discharge"
{
    SubShader
    {
        Tags { "Queue"="Transparent+4" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Pass
        {
            ZWrite Off Cull Off ZTest LEqual
            Blend One OneMinusSrcAlpha
            ColorMask RGB
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex tube
            #pragma fragment filament
            #include "UnityCG.cginc"
            struct Vertex
            {
                float4 vertex:POSITION;
                float2 uv:TEXCOORD0;
                half4 color:COLOR;
            };
            struct Point
            {
                float4 clipPos:SV_POSITION;
                float3 uvz:TEXCOORD0;
                half4 color:COLOR;
            };
            Point tube(Vertex v)
            {
                Point o;
                o.clipPos=UnityObjectToClipPos(v.vertex);
                o.uvz=float3(v.uv,-UnityObjectToViewPos(v.vertex).z);
                o.color=v.color;
                return o;
            }
            half4 filament(Point i):SV_Target
            {
                float d=2*i.uvz.y-1;
                float edge=d*d;
                // Integrate subpixel hot cores over the pixel footprint.
                float w=min(1.0,.63*fwidth(d));
                float width=1+10*w*w;
                half core=exp2(-26*edge/width)*rsqrt(width);
                half envelope=saturate(1-edge);
                half glow=envelope*envelope;
                // A passing tracer fades out near the viewer. The eye never sees its cut end.
                half brightness=i.color.a*smoothstep(.13,.78,i.uvz.z);
                half3 hot=lerp(i.color.rgb,half3(1.0,.968,.89),.62);
                half3 radiance=glow*i.color.rgb*.51+core*hot*1.06;
                return half4(brightness*radiance,brightness*(.2*glow+.64*core));
            }
            ENDCG
        }
    }
    Fallback Off
}

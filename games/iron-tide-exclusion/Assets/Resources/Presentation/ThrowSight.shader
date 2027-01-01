Shader "Hidden/Iron Tide/ThrowSight"
{
    SubShader
    {
        Tags {"Queue"="Transparent+2" "RenderType"="Transparent" "IgnoreProjector"="True"}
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
            struct trace
            {
                float4 pos:SV_POSITION;
                float2 uv:TEXCOORD0;
                float depth:TEXCOORD1;
                fixed4 color:COLOR;
            };
            trace vert(vertex v)
            {
                trace o;
                o.pos=UnityObjectToClipPos(v.pos);
                o.uv=v.uv;
                o.color=v.color;
                o.depth=-UnityObjectToViewPos(v.pos).z;
                return o;
            }
            half4 frag(trace v):SV_Target
            {
                float d=abs(v.uv.y-.5);
                float px=d/max(.00005,fwidth(v.uv.y));
                float aa=1-smoothstep(.34,.50,d);
                // UV x is distance in metres. Far dashes blend into a
                // continuous hairline when a period falls below 4 pixels.
                float u=v.uv.x*2.86;
                float du=fwidth(u);
                float gap=smoothstep(.31-min(.15,du),.33+min(.15,du),abs(frac(u+.19)-.5));
                float dash=1-.86*gap*(1-smoothstep(.095,.32,du));
                float band=1-smoothstep(.44,1.83,px);
                float border=1-smoothstep(1.2,2.87,px);
                half3 edge=half3(.012,.032,.039);
                half3 ink=lerp(v.color.rgb,half3(.97,1,1),.25*(1-smoothstep(.04,.81,px)));
                half opacity=aa*smoothstep(.26,.71,v.depth)*dash*v.color.a;
                return half4(lerp(edge,ink,band),opacity*(.68*border+.32*band));
            }
            ENDCG
        }
    }
}

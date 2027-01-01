Shader "Iron Tide/Workshop metal"
{
    Properties
    {
        _Color ("Body tint", Color) = (1,1,1,1)
        _MainTex ("Pigment", 2D) = "white" {}
        [NoScaleOffset] _MetallicGlossMap ("Metal, edge field, roughness, smoothness", 2D) = "white" {}
        [Normal] [NoScaleOffset] _BumpMap ("Brushed and pitted surface", 2D) = "bump" {}
        _BumpScale ("Relief", Range(0,2)) = 1
        _GlossMapScale ("Smoothness", Range(0,1)) = 1
        [HideInInspector] _PatinaAnchor("Stationary coating origin",Vector)=(0,0,0,0)
        _Reveal ("Exposed metal", Range(0,1)) = .7
        _Cavity ("Joint deposit", Range(0,1)) = .71
        [HideInInspector] _Metallic ("Inspector base metal", Range(0,1)) = .3
        [HideInInspector] _Glossiness ("Inspector base gloss", Range(0,1)) = .4
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        LOD 300
        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows addshadow vertex:vert
        #pragma target 3.5
        #pragma multi_compile_instancing
        #include "UnityStandardUtils.cginc"

        sampler2D _MainTex, _MetallicGlossMap, _BumpMap;
        float4 _MainTex_ST;
        float4 _PatinaAnchor;
        half4 _Color;
        half _BumpScale, _GlossMapScale, _Reveal, _Cavity;
        struct Input { float4 fieldCoord; };

        void vert(inout appdata_full v, out Input data)
        {
            UNITY_INITIALIZE_OUTPUT(Input, data);
            // UV0 has physical two-metre pitch. UV1.x stores the finite-range contact bake,
            // UV1.y the wear potential of exposed bevels. Both remain fixed on moving assemblies.
            float3 origin = mul(unity_ObjectToWorld, float4(0,0,0,1)).xyz;
            origin=lerp(origin,_PatinaAnchor.xyz,_PatinaAnchor.w);
            float2 offset = frac(float2(dot(origin, float3(.1861,.0713,.0397)),
                                        dot(origin, float3(.0337,.0379,.1691))));
            data.fieldCoord = float4(TRANSFORM_TEX(v.texcoord.xy, _MainTex) + offset, v.texcoord1.xy);
        }

        void surf(Input data, inout SurfaceOutputStandard o)
        {
            float2 uv = data.fieldCoord.xy;
            half4 metal = tex2D(_MetallicGlossMap,uv);
            half3 coat = tex2D(_MainTex,uv).rgb * _Color.rgb;
            half grime = saturate(data.fieldCoord.z) * _Cavity;
            half wear = saturate(metal.g * 2.47h - .721h) * _Reveal * saturate(data.fieldCoord.w);
            // A cut through paint exposes polished alloy. Dark grease accumulates at joints.
            o.Albedo = lerp(coat, half3(.293h,.292h,.260h), wear) * (1 - grime*.435h);
            o.Metallic = lerp(metal.r,.832h,wear) * (1 - grime*.215h);
            o.Smoothness = saturate(lerp(metal.a,.667h,wear) * _GlossMapScale - .097h*grime);
            o.Normal = UnpackScaleNormal(tex2D(_BumpMap,uv),_BumpScale);
            o.Occlusion = 1 - .742h*grime;
            o.Alpha = 1;
        }
        ENDCG
    }
    Fallback "Standard"
}

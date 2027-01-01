Shader "Iron Tide/Flight ceramics"
{
    Properties
    {
        _Color ("Body tint", Color) = (1,1,1,1)
        _MainTex ("Coating", 2D) = "white" {}
        [NoScaleOffset] _MetallicGlossMap ("Metal, edge field, roughness and gloss", 2D) = "white" {}
        [Normal] [NoScaleOffset] _BumpMap ("Milling", 2D) = "bump" {}
        _BumpScale ("Relief", Range(0,2)) = 1
        _GlossMapScale ("Gloss", Range(0,1)) = 1
        _Reveal ("Exposed alloy", Range(0,1)) = .7
        _Cavity ("Deposit", Range(0,1)) = .71
        [HideInInspector] _Metallic ("Inspector metal", Range(0,1)) = .3
        [HideInInspector] _Glossiness ("Inspector gloss", Range(0,1)) = .4
        [HideInInspector] _GearLift ("Shoe offset and journal ratio", Vector) = (0,0,0,0)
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
        float4 _GearLift;
        half4 _Color;
        half _BumpScale, _GlossMapScale, _Reveal, _Cavity;
        struct Input
        {
            float4 fieldCoord;
            half3 alloy;
        };
        void vert(inout appdata_full v, out Input data)
        {
            UNITY_INITIALIZE_OUTPUT(Input, data);
            // FlightTint.a is constant over each rigid component of the skiff.
            // Opaque paint, tangents and normals are unchanged by a translation.
            // addshadow uses this same vertex function for the shadow caster.
            float shoe = step(v.color.a, .25h);
            float journal = step(v.color.a, .75h) - shoe;
            v.vertex.xyz += _GearLift.xyz * (shoe + journal * _GearLift.w);
            // Both the joint bake and the coating follow the vehicle into flight.
            data.fieldCoord = float4(TRANSFORM_TEX(v.texcoord.xy, _MainTex), v.texcoord1.xy);
            data.alloy = v.color.rgb;
        }
        void surf(Input data, inout SurfaceOutputStandard o)
        {
            float2 uv = data.fieldCoord.xy;
            half4 metal = tex2D(_MetallicGlossMap,uv);
            half3 coat = tex2D(_MainTex,uv).rgb * _Color.rgb * data.alloy;
            half dirt = saturate(data.fieldCoord.z) * _Cavity;
            half burnish = saturate(metal.g * 2.47h - .721h) * _Reveal * saturate(data.fieldCoord.w);
            half glass = saturate((data.alloy.b - data.alloy.r) * 6.0h) * saturate((.67h-data.alloy.r)*5.0h);
            half aid = saturate((data.alloy.r-data.alloy.g-.55h)*4.0h) * saturate((data.alloy.b-data.alloy.g)*8.0h);
            burnish *= 1.0h - .79h * glass;
            o.Albedo = lerp(coat, half3(.293h,.292h,.26h), burnish) * (1.0h - dirt*.48h);
            o.Metallic = lerp(metal.r,.832h,burnish) * (1.0h - dirt*.23h);
            o.Smoothness = saturate(lerp(metal.a,.673h,burnish) * _GlossMapScale - .11h*dirt + glass*.19h);
            o.Normal = UnpackScaleNormal(tex2D(_BumpMap,uv),_BumpScale * (1.0h - .61h*glass));
            o.Occlusion = 1.0h - .742h*dirt;
            o.Emission = half3(.89h, .019h, .153h) * aid;
            o.Alpha = 1;
        }
        ENDCG
    }
    Fallback "Standard"
}

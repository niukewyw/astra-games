// LOD0 through LOD2 reference the same source maps as the original station materials.
// One wrap sampler, explicit gradients at discontinuous material boundaries, no atlas gutters.
Shader "Iron Tide/Tidal bridge"
{
    Properties
    {
        [NoScaleOffset] _Layer0 ("Gunmetal albedo", 2D) = "white" {}
        [NoScaleOffset] _Metal0 ("Gunmetal metal/smoothness", 2D) = "black" {}
        [NoScaleOffset][Normal] _Normal0 ("Gunmetal normal", 2D) = "bump" {}
        _Tint0 ("Gunmetal tint", Color) = (1,1,1,1)
        _Scales0 ("Gunmetal normal and gloss scales", Vector) = (1,1,0,0)
        [NoScaleOffset] _Layer1 ("Patina albedo", 2D) = "white" {}
        [NoScaleOffset] _Metal1 ("Patina metal/smoothness", 2D) = "black" {}
        [NoScaleOffset][Normal] _Normal1 ("Patina normal", 2D) = "bump" {}
        _Tint1 ("Patina tint", Color) = (1,1,1,1)
        _Scales1 ("Patina normal and gloss scales", Vector) = (1,1,0,0)
        [NoScaleOffset] _Layer2 ("Lens albedo", 2D) = "white" {}
        [NoScaleOffset] _Metal2 ("Lens metal/smoothness", 2D) = "black" {}
        [NoScaleOffset][Normal] _Normal2 ("Lens normal", 2D) = "bump" {}
        _Tint2 ("Lens tint", Color) = (1,1,1,1)
        _Scales2 ("Lens normal and gloss scales", Vector) = (1,1,0,0)
        [NoScaleOffset] _Layer3 ("Steel albedo", 2D) = "white" {}
        [NoScaleOffset] _Metal3 ("Steel metal/smoothness", 2D) = "black" {}
        [NoScaleOffset][Normal] _Normal3 ("Steel normal", 2D) = "bump" {}
        _Tint3 ("Steel tint", Color) = (1,1,1,1)
        _Scales3 ("Steel normal and gloss scales", Vector) = (1,1,0,0)
        [NoScaleOffset] _Layer4 ("Chalk albedo", 2D) = "white" {}
        [NoScaleOffset] _Metal4 ("Chalk metal/smoothness", 2D) = "black" {}
        [NoScaleOffset][Normal] _Normal4 ("Chalk normal", 2D) = "bump" {}
        _Tint4 ("Chalk tint", Color) = (1,1,1,1)
        _Scales4 ("Chalk normal and gloss scales", Vector) = (1,1,0,0)
        [NoScaleOffset] _Layer5 ("Oxide albedo", 2D) = "white" {}
        [NoScaleOffset] _Metal5 ("Oxide metal/smoothness", 2D) = "black" {}
        [NoScaleOffset][Normal] _Normal5 ("Oxide normal", 2D) = "bump" {}
        _Tint5 ("Oxide tint", Color) = (1,1,1,1)
        _Scales5 ("Oxide normal and gloss scales", Vector) = (1,1,0,0)
        _LampColor ("Inspection glass", Color) = (1,.75,.36,1)
        [HDR] _LampEmission ("Inspection emission", Color) = (1.85,.98,.26,1)
        _LampPBR ("Inspection metal and gloss", Vector) = (.08,.62,0,0)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        LOD 300
        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows addshadow vertex:vert
        #pragma target 4.5
        #pragma multi_compile_instancing
        #include "UnityStandardUtils.cginc"
        // The surface analyser uses legacy sampler2D, the player consumes separate D3D11 textures.
        #if defined(UNITY_SEPARATE_TEXTURE_SAMPLER)
            #define BRIDGE_SAMPLE(tex) tex.SampleGrad(sampler_Layer0, uv, dx, dy)
        #else
            #define BRIDGE_SAMPLE(tex) tex2Dgrad(tex, uv, dx, dy)
        #endif
        UNITY_DECLARE_TEX2D(_Layer0);
        UNITY_DECLARE_TEX2D_NOSAMPLER(_Metal0);
        UNITY_DECLARE_TEX2D_NOSAMPLER(_Normal0);
        half4 _Tint0;
        float4 _Scales0;
        UNITY_DECLARE_TEX2D_NOSAMPLER(_Layer1);
        UNITY_DECLARE_TEX2D_NOSAMPLER(_Metal1);
        UNITY_DECLARE_TEX2D_NOSAMPLER(_Normal1);
        half4 _Tint1;
        float4 _Scales1;
        UNITY_DECLARE_TEX2D_NOSAMPLER(_Layer2);
        UNITY_DECLARE_TEX2D_NOSAMPLER(_Metal2);
        UNITY_DECLARE_TEX2D_NOSAMPLER(_Normal2);
        half4 _Tint2;
        float4 _Scales2;
        UNITY_DECLARE_TEX2D_NOSAMPLER(_Layer3);
        UNITY_DECLARE_TEX2D_NOSAMPLER(_Metal3);
        UNITY_DECLARE_TEX2D_NOSAMPLER(_Normal3);
        half4 _Tint3;
        float4 _Scales3;
        UNITY_DECLARE_TEX2D_NOSAMPLER(_Layer4);
        UNITY_DECLARE_TEX2D_NOSAMPLER(_Metal4);
        UNITY_DECLARE_TEX2D_NOSAMPLER(_Normal4);
        half4 _Tint4;
        float4 _Scales4;
        UNITY_DECLARE_TEX2D_NOSAMPLER(_Layer5);
        UNITY_DECLARE_TEX2D_NOSAMPLER(_Metal5);
        UNITY_DECLARE_TEX2D_NOSAMPLER(_Normal5);
        half4 _Tint5;
        float4 _Scales5;
        half4 _LampColor, _LampEmission, _LampPBR;

        struct Input { float3 deckUV; float3 worldPos; };
        void vert(inout appdata_full v, out Input output)
        {
            UNITY_INITIALIZE_OUTPUT(Input, output);
            output.deckUV = float3(v.texcoord.xy, v.texcoord3.x);
        }

        void surf(Input input, inout SurfaceOutputStandard o)
        {
            float2 uv = input.deckUV.xy;
            float2 dx = ddx(uv), dy = ddy(uv);
            float layer = input.deckUV.z;
            o.Emission = 0;
            o.Alpha = 1;
            UNITY_BRANCH if (layer < 0.5)
            {
                o.Albedo = BRIDGE_SAMPLE(_Layer0).rgb * _Tint0.rgb * half3(.877,.932,.957);
                half4 packed0 = BRIDGE_SAMPLE(_Metal0);
                o.Metallic = packed0.r;
                // Residual water collects in the rolled grain. Use the authored
                // gloss variation to break up the reflection without a new map.
                o.Smoothness = min(.762, saturate((packed0.a*1.29+.078) * _Scales0.y));
                o.Normal = UnpackScaleNormal(BRIDGE_SAMPLE(_Normal0), _Scales0.x*.922);
            }
            else if (layer < 1.5)
            {
                o.Albedo = BRIDGE_SAMPLE(_Layer1).rgb * _Tint1.rgb * half3(.68,.69,.77);
                half4 packed1 = BRIDGE_SAMPLE(_Metal1);
                o.Metallic = packed1.r;
                o.Smoothness = saturate(packed1.a * _Scales1.y + .057);
                o.Normal = UnpackScaleNormal(BRIDGE_SAMPLE(_Normal1), _Scales1.x);
            }
            else if (layer < 2.5)
            {
                o.Albedo = BRIDGE_SAMPLE(_Layer2).rgb * _Tint2.rgb;
                half4 packed2 = BRIDGE_SAMPLE(_Metal2);
                o.Metallic = packed2.r;
                o.Smoothness = packed2.a * _Scales2.y;
                o.Normal = UnpackScaleNormal(BRIDGE_SAMPLE(_Normal2), _Scales2.x);
            }
            else if (layer < 3.5)
            {
                o.Albedo = BRIDGE_SAMPLE(_Layer3).rgb * _Tint3.rgb;
                half4 packed3 = BRIDGE_SAMPLE(_Metal3);
                o.Metallic = packed3.r;
                o.Smoothness = packed3.a * _Scales3.y;
                o.Normal = UnpackScaleNormal(BRIDGE_SAMPLE(_Normal3), _Scales3.x);
            }
            else if (layer < 4.5)
            {
                o.Albedo = BRIDGE_SAMPLE(_Layer4).rgb * _Tint4.rgb * half3(.275,.322,.331);
                half4 packed4 = BRIDGE_SAMPLE(_Metal4);
                o.Metallic = packed4.r;
                o.Smoothness = packed4.a * _Scales4.y;
                o.Normal = UnpackScaleNormal(BRIDGE_SAMPLE(_Normal4), _Scales4.x);
            }
            else if (layer < 5.5)
            {
                o.Albedo = BRIDGE_SAMPLE(_Layer5).rgb * _Tint5.rgb;
                half4 packed5 = BRIDGE_SAMPLE(_Metal5);
                o.Metallic = packed5.r;
                o.Smoothness = packed5.a * _Scales5.y;
                o.Normal = UnpackScaleNormal(BRIDGE_SAMPLE(_Normal5), _Scales5.x);
            }
            else
            {
                o.Albedo = _LampColor.rgb * .56;
                o.Normal = half3(0,0,1);
                o.Metallic = _LampPBR.x;
                o.Smoothness = _LampPBR.y;
                o.Emission = _LampEmission.rgb * half3(.42,.49,.54);
            }
            // Recessed luminous inserts in the actual lower chord, on the
            // inboard face only. Keep the termination clear of each splice.
            // The world datum also keeps all three decimated LODs registered.
            float h = abs(input.worldPos.y - 4.832);
            UNITY_BRANCH if (h < .047)
            {
                float2 p = abs(input.worldPos.xz);
                float panel = abs(abs(p.y - 4.5) - 2.25);
                half inset = saturate((.047 - h)*91) * saturate((.624 - panel)*52);
                o.Emission += half3(.256,1.46,1.67)*inset*saturate((.104-abs(p.x-6.063))*40);
            }
        }
        ENDCG
    }
    Fallback "Standard"
}

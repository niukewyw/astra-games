Shader "Iron Tide/F17 Textile"
{
    Properties
    {
        _Color ("Dye", Color) = (.241,.231,.245,1)
        [NoScaleOffset] _MainTex ("Thread slopes RG, dye B, nap A", 2D) = "gray" {}
        _Metallic ("Metallic", Range(0,1)) = 0
        _Glossiness ("Smoothness", Range(0,1)) = .185
        _Warp ("Webbing", Range(0,1)) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        LOD 300
        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows addshadow vertex:vert
        #pragma target 3.5
        #pragma multi_compile_instancing
        sampler2D _MainTex;
        half4 _Color;
        half _Metallic, _Glossiness, _Warp;

        struct Input { float4 cloth; };
        void vert(inout appdata_full v, out Input d)
        {
            UNITY_INITIALIZE_OUTPUT(Input,d);
            // UVs belong to the original two-metre panels, before articulation.
            d.cloth = float4(v.texcoord.xy, v.texcoord1.xy);
        }

        half resolved(float2 uv)
        {
            // 64 yarn bundles per tile. Fade slopes before the Nyquist limit.
            float2 footprint = fwidth(uv * 64.0);
            return 1.0 - smoothstep(.18, .47, max(footprint.x, footprint.y));
        }

        void surf(Input d, inout SurfaceOutputStandard o)
        {
            float2 uv = d.cloth.xy * lerp(float2(6.4,6.4), float2(8.0,9.6), _Warp);
            float2 foldUV = uv * float2(.416,.352) + float2(.327,.674);
            half4 yarn = tex2D(_MainTex,uv) - .5h;
            half4 fold = tex2D(_MainTex,foldUV) - .5h;
            half detail = resolved(uv);
            half form = resolved(foldUV);
            half cavity = saturate(d.cloth.z);
            half exposed = saturate(d.cloth.w) * (1 - cavity);

            // Scuff the raised fibres on the existing fold and seam edges.
            half dye = 1 + yarn.b * .37h + fold.b * .21h;
            half fade = exposed * (.23h + .21h * fold.b);
            half3 fibre = _Color.rgb * dye + fade * half3(.239h,.234h,.223h);
            o.Albedo = fibre * (1 - .36h * cavity);

            half2 slopes = yarn.rg * (.47h * detail) + fold.rg * (.179h * form);
            slopes.x *= 1 - .41h * _Warp;
            o.Normal = normalize(half3(slopes,1));
            o.Metallic = _Metallic;
            o.Smoothness = saturate(_Glossiness - yarn.a * .092h - fold.a * .129h
                                    + .038h * exposed - .060h * cavity);
            o.Occlusion = 1 - .52h * cavity;
            o.Alpha = 1;
        }
        ENDCG
    }
    Fallback "Standard"
}

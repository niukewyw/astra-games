Shader "Iron Tide/Cinder"
{
    Properties
    {
        _MainTex ("Mineral pigment", 2D) = "white" {}
        [Normal] _BumpMap ("Directional wear", 2D) = "bump" {}
        _Matter ("Metal, cavity, heat, polish", 2D) = "white" {}
        _Threat ("Open carapace", Range(0,1)) = 0
        _Pulse ("Ember pulse", Range(-.2,1)) = 0
        _Vital ("Heat remaining", Range(0,1)) = 1
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        LOD 300
        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows addshadow vertex:vert
        #pragma target 3.0
        #include "UnityStandardUtils.cginc"

        sampler2D _MainTex, _Matter, _BumpMap;
        half _Threat, _Pulse, _Vital;
        struct Input
        {
            float4 chart;
            float3 viewDir;
        };
        void vert(inout appdata_full v, out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input, o);
            // Preserve the second authored UV set for short-range occlusion
            // and tissue ID. This moving surface is never lightmapped.
            o.chart = float4(v.texcoord.xy, v.texcoord1.xy);
        }
        void surf(Input i, inout SurfaceOutputStandard o)
        {
            half3 pigment = tex2D(_MainTex, i.chart.xy).rgb;
            half4 finish = tex2D(_Matter, i.chart.xy);
            half cavity = saturate(i.chart.z * finish.g);
            half sense = step(.8h, i.chart.w);
            half veins = step(.49h, i.chart.w);
            half shell = step(.18h, i.chart.w) - veins;
            o.Normal = UnpackScaleNormal(tex2D(_BumpMap, i.chart.xy), .86h);
            o.Metallic = finish.r;
            o.Smoothness = finish.a;
            o.Occlusion = cavity;
            // Heat is masked by the actual glass and filament charts. Dead
            // lenses cool through dark copper and stop emitting entirely.
            o.Albedo = pigment * lerp(.48h, 1.h, cavity) * lerp(1.h, _Vital * .58h + .096h, veins);
            half edge = 1.h - saturate(dot(normalize(i.viewDir), o.Normal));
            half3 grazing = half3(.033h,.047h,.107h) * shell * cavity * edge * edge * edge;
            half heat = finish.b * veins * _Vital;
            half3 glow = pigment * lerp(1.12h, 1.34h, sense);
            #if !defined(UNITY_COLORSPACE_GAMMA)
            glow *= 2.7h;
            grazing *= .14h;
            #endif
            o.Emission = grazing + glow * heat * (1.h + _Pulse + _Threat * 1.29h);
            o.Alpha = 1;
        }
        ENDCG
    }
    FallBack "Standard"
}

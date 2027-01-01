Shader "Iron Tide/K4 ceramic and enamel"
{
    Properties
    {
        [NoScaleOffset] _MainTex ("Coating and contact", 2D) = "white" {}
        [NoScaleOffset] _Response ("Tangent XY, smooth, metal", 2D) = "white" {}
        _Light ("Bounced light", Range(0,1)) = .77
        [HideInInspector] _Core ("Centre and scale",Vector) = (0,0,0,1)
        [HideInInspector] _Radial ("Projected tangent",Vector) = (1,0,0,0)
        [HideInInspector] _Vertical ("World up",Vector) = (0,1,0,0)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "DisableBatching"="True" }
        LOD 260
        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows addshadow vertex:vert
        #pragma target 3.5
        #pragma multi_compile_instancing
        #include "UnityCG.cginc"
        sampler2D _MainTex, _Response;
        half _Light;
        float4 _Core,_Radial,_Vertical;
        struct Input
        {
            float2 uv_MainTex;
            float3 local;
            float3 normalOS;

        };
        void vert(inout appdata_full v,out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input,o);
            o.local=v.vertex.xyz;
            o.normalOS=v.normal;
        }
        void surf(Input IN,inout SurfaceOutputStandard o)
        {
            half4 coat=tex2D(_MainTex,IN.uv_MainTex);
            half4 stock=tex2D(_Response,IN.uv_MainTex);
            half2 n=(stock.xy*2-1);
            o.Normal=half3(n,sqrt(saturate(1-dot(n,n))));
            o.Albedo=coat.rgb*(.68h+.32h*coat.a);
            o.Occlusion=coat.a;
            o.Smoothness=stock.b;
            o.Metallic=stock.a;
            // Convert the imported basis to a metric frame. This
            // local analytic source stays on the two ceramic cheeks when the
            // turntable spins, without additional shadowing pixel lights.
            float3 fieldOffset=(IN.local-_Core.xyz)*_Core.w;
            float3 up=_Vertical.xyz,across=_Radial.xyz;
            float3 radial=dot(fieldOffset,across)*across+dot(fieldOffset,up)*up;
            float3 nearest=radial*(.0897*rsqrt(max(1.e-6,dot(radial,radial))))-fieldOffset;
            float range2=dot(nearest,nearest);
            half facing=saturate(.19+dot(normalize(IN.normalOS),nearest*rsqrt(max(range2,1.e-8)))*.88);
            half falloff=1/(1+range2*660);
            half reflected=facing*falloff*saturate(.33h+coat.a);
            o.Emission=_Light*half3(.006,1.06,.94)*lerp(coat.rgb,half3(1,1,1),.21h)*reflected;
            o.Alpha=1;
        }
        ENDCG
    }
    Fallback "Standard"
}

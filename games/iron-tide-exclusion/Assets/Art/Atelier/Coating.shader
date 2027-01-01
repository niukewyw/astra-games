Shader "Helios/Enamel and alloy"
{
    Properties
    {
        _Color("Finish",Color) = (.4,.4,.4,1)
        _MainTex("Machining, wear and roughness",2D)="gray"{}
        _Metallic("Alloy",Range(0,1))=.7
        _Smoothness("Specular sharpness",Range(0,1))=.55
        _Wear("Edge wear",Range(0,1))=.48
        _Grain("Tool depth",Range(0,3))=1
        _Light("Diffuser",Range(0,8))=0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        LOD 300
        CGPROGRAM
        #pragma target 3.5
        #pragma surface surf Standard fullforwardshadows addshadow
        #pragma multi_compile_instancing
        sampler2D _MainTex;
        half4 _Color;
        half _Metallic, _Smoothness, _Wear, _Grain, _Light;

        struct Input
        {
            float2 uv_MainTex;
            half4 patina : COLOR;
        };

        void surf(Input IN, inout SurfaceOutputStandard surface)
        {
            float2 uv=IN.uv_MainTex;
            half4 grain=tex2D(_MainTex,uv);
            // A coarser, rotated mask keeps abrasions clustered instead of outlining every panel.
            half4 streaks=tex2D(_MainTex,float2(uv.y,-uv.x)*.271+float2(.147,.42));
            half ao=IN.patina.r;
            half broken=smoothstep(.383h,.59h,streaks.b+grain.b*.34h-.145h);
            half high=smoothstep(.675h,.96h,grain.b);
            half burnish=IN.patina.g*(.17h+broken*.829h);
            half fleck=high*lerp(.5h,1.34h,broken);
            half wear=saturate((burnish+fleck)*_Wear);
            half grime=saturate((1-ao)*1.36h+max(0,.53h-streaks.b)*1.11h);
            half3 tone=_Color.rgb*(.91h+(grain.b-.42h)*.42h+streaks.b*.19h);
            tone*=1-grime*half3(.29h,.32h,.37h);
            #ifdef UNITY_COLORSPACE_GAMMA
                const half3 exposed=half3(.631h,.62h,.577h);
            #else
                const half3 exposed=half3(.356h,.343h,.291h);
            #endif
            half2 n=(grain.rg*2-1)*_Grain;
            surface.Normal=normalize(half3(n,1));
            surface.Albedo=lerp(tone,exposed,wear)*lerp(.56h,1.h,ao);
            surface.Metallic=lerp(_Metallic,.92h,wear);
            surface.Smoothness=clamp(lerp(_Smoothness,.76h,wear)+(.5h-grain.a)*.37h+
                (.52h-streaks.a)*.25h-grime*.12h,.11h,.895h);
            surface.Occlusion=ao;
            surface.Emission=_Light*_Color.rgb;
            surface.Alpha=1;
        }
        ENDCG
    }
    FallBack "Standard"
}

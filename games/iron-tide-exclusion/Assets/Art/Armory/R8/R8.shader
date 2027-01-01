Shader "Iron Tide/R8 rotor"
{
    Properties
    {
        [NoScaleOffset] _MainTex("Ceramic, metal, rubber, contact",2D)="white"{}
        [NoScaleOffset] _Response("Tangent XY, smoothness, metallic",2D)="white"{}
        _Glow("Relay",Range(0,2))=1
        [HideInInspector] _Bearing("Rotor normal and scale",Vector)=(0,1,0,1)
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
        sampler2D _MainTex,_Response;
        half _Glow;
        float4 _Bearing;
        struct Input
        {
            float2 uv_MainTex;
            float2 field;
            float3 localPos;
        };
        void vert(inout appdata_full v,out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input,o);
            o.field=v.texcoord1.xy;
            o.localPos=v.vertex.xyz*_Bearing.w;
        }
        void surf(Input i,inout SurfaceOutputStandard o)
        {
            half4 coat=tex2D(_MainTex,i.uv_MainTex);
            half4 info=tex2D(_Response,i.uv_MainTex);
            half2 slope=info.xy*2-1;
            o.Normal=half3(slope,sqrt(saturate(1-dot(slope,slope))));
            half relay=1-step(.25,abs(i.field.x-3));
            half ao=lerp(coat.a,1,relay);
            o.Albedo=coat.rgb*(.64h+.36h*ao)*(1-.77h*relay);
            o.Occlusion=ao;
            o.Smoothness=info.b;
            o.Metallic=info.a;
            // The material tag remains constant across a triangle. Only the
            // glass uses coat alpha as a measure of lens transmission.
            half core=coat.a*coat.a;
            half3 violet=lerp(half3(.31h,.028h,.66h),half3(.845h,.472h,1.508h),core);
            half rear=step(1.5,i.field.y);
            // Evaluate bounce from the annulus in metres. The lens has no
            // realtime point lights, even when the disc is spinning.
            float height=dot(i.localPos,_Bearing.xyz);
            float radius=length(i.localPos-_Bearing.xyz*height);
            float2 d=float2(radius-.03703,height-.0138);
            half reach=1/(1+dot(d,d)*54200);
            half3 bounce=half3(.183,.044,.318)*reach*(.28+.72*ao)*(1-relay);
            half3 room=coat.rgb*(.058h+.148h*info.a)*ao*(1-relay);
            o.Emission=room+_Glow*(violet*relay*(1-rear*.33h)+bounce);
            o.Alpha=1;
        }
        ENDCG
    }
    Fallback "Standard"
}

Shader "Iron Tide/K12 cast shell"
{
    Properties
    {
        [NoScaleOffset] _MainTex ("Enamel and contact",2D)="white"{}
        [NoScaleOffset] _Response ("Tangent XY, polish and alloy",2D)="white"{}
        [HideInInspector] _Threat ("Clamping",Float)=0
        [HideInInspector] _Vital ("Power",Float)=1
        [HideInInspector] _Pulse ("Impact",Float)=0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "DisableBatching"="True" }
        LOD 245
        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows addshadow vertex:vert
        #pragma target 3.5
        #include "UnityCG.cginc"
        sampler2D _MainTex, _Response;
        half _Threat,_Vital,_Pulse;
        struct Input { float2 uv_MainTex; float2 finish; };
        void vert(inout appdata_full v,out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input,o);
            o.finish=v.texcoord1.xy;
        }
        void surf(Input i,inout SurfaceOutputStandard o)
        {
            half4 coat=tex2D(_MainTex,i.uv_MainTex);
            half4 alloy=tex2D(_Response,i.uv_MainTex);
            half2 xy=alloy.rg*2.-1.;
            o.Normal=half3(xy,sqrt(saturate(1.-dot(xy,xy))));
            o.Albedo=coat.rgb*(.38+.62*coat.a);
            o.Occlusion=coat.a*coat.a;
            o.Metallic=alloy.a;
            o.Smoothness=clamp(alloy.b,.155,.828);
            o.Alpha=1.;
            half light=i.finish.x;
            half power=saturate(_Vital);
            half intent=saturate(_Threat);
            half3 warm=lerp(half3(1.5,.016,.004),half3(2.67,.35,.034),intent);
            half3 answer=coat.rgb*coat.a*(.032+.115*alloy.a);
            if(light>.5)
            {
                half lum=light<1.5?1.45:light<2.5?.856:light<3.5?.133:.323;
                answer+=warm*(lum*(.88+intent*1.44)*power);
                o.Albedo*=lerp(.092,.81,power);
                o.Occlusion=1.;
            }
            else if(i.finish.y>.5 && i.finish.y<1.5) answer+=intent*power*half3(.153,.019,.004);
            o.Emission=answer+saturate(_Pulse)*half3(.431,.23,.131)*coat.a;
        }
        ENDCG
    }
    FallBack "Diffuse"
}

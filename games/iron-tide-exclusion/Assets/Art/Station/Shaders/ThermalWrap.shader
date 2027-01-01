Shader "Iron Tide/Thermal wrap"
{
    Properties
    {
        _Color ("Fabric",Color) = (.65,.304,.149,1)
        _MainTex ("Abrasion channel",2D) = "white" {}
        [Normal][NoScaleOffset] _BumpMap ("Grain",2D)="bump"{}
        [NoScaleOffset] _MetallicGlossMap ("Grease and roughness",2D)="gray"{}
        _Metallic ("Foil",Range(0,1))=.03
        _Glossiness ("Coating",Range(0,1))=.39
        _Warp ("Webbing",Range(0,1))=0
        [HideInInspector] _PatinaAnchor("Garment origin",Vector)=(0,0,0,0)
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
        sampler2D _MainTex,_BumpMap,_MetallicGlossMap;
        half4 _Color;
        float4 _PatinaAnchor;
        half _Metallic,_Glossiness,_Warp;
        struct Input {float4 cloth;};
        void vert(inout appdata_full v,out Input d)
        {
            UNITY_INITIALIZE_OUTPUT(Input,d);
            float2 origin=mul(unity_ObjectToWorld,float4(0,0,0,1)).xz;
            float2 install=frac(lerp(origin,_PatinaAnchor.xz,_PatinaAnchor.w)*.057);
            d.cloth=float4(v.texcoord.xy+install,v.texcoord1.xy);
        }
        half thread(float w)
        {
            // Use screen derivatives to extinguish the warp and weft before they alias.
            float footprint=max(fwidth(w),.0001);
            float phase=abs(frac(w)-.5);
            return (1-smoothstep(.044,.061+footprint,phase))*(1-smoothstep(.17,.66,footprint));
        }
        void surf(Input d,inout SurfaceOutputStandard o)
        {
            float2 uv=d.cloth.xy;
            float2 skew=float2(dot(uv,float2(.842,-.23)), dot(uv,float2(.266,.754)));
            half4 grit=tex2D(_MetallicGlossMap,skew);
            half4 patina=tex2D(_MainTex,uv*.893);
            half3 small=UnpackScaleNormal(tex2D(_BumpMap,uv*2.147),.51h);
            half3 creases=UnpackScaleNormal(tex2D(_BumpMap,skew*.563),.67h);
            float2 weave=(uv+creases.xy*.0022)*float2(135,116);
            half weft=thread(weave.x);
            half warp=thread(weave.y);
            half rib=thread(weave.y*4.77);
            half wear=saturate(grit.g*2.1h-.725h);
            half cavity=saturate(d.cloth.z);
            half3 pigment=_Color.rgb*clamp(.63h+patina.r*1.52h+grit.a*.448h,.51h,1.22h);
            pigment=lerp(pigment,pigment*half3(1.247,1.381,1.529),wear);
            half fresnel=lerp(.133h,.209h,_Warp);
            o.Albedo=pigment*(1-.484h*cavity)*lerp(1-.083h*(warp+weft),1-.168h*rib,_Warp);
            o.Normal=BlendNormals(creases,small);
            o.Normal=normalize(o.Normal+half3(weft*fresnel,(warp+rib*_Warp)*fresnel,0));
            o.Metallic=_Metallic;
            o.Occlusion=1-.711h*cavity;
            o.Smoothness=saturate(_Glossiness+(grit.a-.5h)*.33h-.086h*cavity);
            o.Alpha=1;
        }
        ENDCG
    }
    Fallback "Standard"
}

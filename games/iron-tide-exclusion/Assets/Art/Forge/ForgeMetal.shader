Shader "Iron Tide/Smelter steel"
{
    Properties
    {
        _Color ("Body tint", Color) = (1,1,1,1)
        _MainTex ("Pigment",2D) = "white" {}
        [NoScaleOffset] _MetallicGlossMap ("Metal and abrasion",2D) = "white" {}
        [Normal] [NoScaleOffset] _BumpMap ("Rolled alloy",2D) = "bump" {}
        [NoScaleOffset] _ScaleField ("Oxide and milling",2D) = "gray" {}
        [NoScaleOffset] _Contacts ("Apron and gallery contacts",2D) = "black" {}
        _BumpScale ("Relief",Float) = 1.1
        _GlossMapScale ("Smoothness", Float) = 1
        _Reveal ("Exposed alloy", Range(0,1)) = .85
        _Cavity ("Crevice buildup", Range(0,1)) = .76
        _Trim ("Copper finish", Range(0,1)) = 0
        _Casing ("Pressed edge wear", Range(0,1)) = 0
        _Stair ("Exposed tread edge", Range(0,1)) = 0
        [Toggle(_DECK_GLAZE)] _Deck ("Pressed floor plate", Float) = 0
        [HideInInspector] _PatinaAnchor("Fixed coating pivot",Vector)=(0,0,0,0)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        LOD 300
        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows addshadow vertex:vert
        #pragma target 3.5
        #pragma multi_compile_instancing
        #pragma shader_feature_local _DECK_GLAZE
        #include "UnityStandardUtils.cginc"

        sampler2D _MainTex, _MetallicGlossMap, _BumpMap, _ScaleField, _Contacts;
        float4 _MainTex_ST, _PatinaAnchor;
        half4 _Color;
        half _BumpScale, _GlossMapScale, _Reveal, _Cavity, _Trim, _Casing, _Stair;
        struct Input { float4 fieldCoord; float3 worldPos; };

        void vert(inout appdata_full v, out Input data)
        {
            UNITY_INITIALIZE_OUTPUT(Input, data);
            float3 origin = mul(unity_ObjectToWorld, float4(0,0,0,1)).xyz;
            origin=lerp(origin,_PatinaAnchor.xyz,_PatinaAnchor.w);
            float2 delta=frac(float2(dot(origin, float3(.1861,.0713,.0397)),
                                     dot(origin, float3(.0337,.0379,.1691))));
            data.fieldCoord=float4(TRANSFORM_TEX(v.texcoord.xy,_MainTex)+delta,v.texcoord1.xy);
        }

        #if defined(_DECK_GLAZE)
        // Reflection along the long axis of a real source. Horizontal
        // spreading depends on the view and rolled microgeometry, so it
        // follows the camera when crossing the apron in either direction.
        float ribbon(float3 p,float3 ray,float3 lamp,float radius)
        {
            float3 q=lamp-p;
            float x=q.x*ray.z-q.z*ray.x;
            float y=q.y-length(q.xz)*max(.04,ray.y);
            float sigma=radius+.016*length(q);
            float d=x*x/(sigma*sigma)+y*y/(sigma*sigma*13.4);
            return exp2(-1.58*d)*smoothstep(0,1,dot(ray.xz,q.xz));
        }
        half3 sheen(float3 p,half3 normal,half3 grit)
        {
            float3 toEye=normalize(_WorldSpaceCameraPos.xyz-p);
            float3 n=normalize(float3(normal.x*.329+(grit.y-.5)*.118,1,
               normal.y*.321+(grit.z-.5)*.097));
            float3 ray=reflect(-toEye,n);
            float u=saturate(1.-toEye.y);
            float3 mirror=float3(abs(p.x),p.y,p.z);
            float3 outRay=float3(ray.x*sign(p.x),ray.y,ray.z);
            float cool=.429*ribbon(mirror,outRay,float3(13.07,2.45,-2.56),.612)
                     +.484*ribbon(mirror,outRay,float3(13.07,2.45,4.14),.609)
                     +1.901*ribbon(mirror,outRay,float3(10.713,2.411,8.114),.892)
                     +.447*ribbon(mirror,outRay,float3(17.33,5.48,-2.56),.48)
                     +.536*ribbon(mirror,outRay,float3(1.46,3.43,-19.63),.372);
            float warm=.831*ribbon(p,ray,float3(0,.38,-16.53),.246)
                     +.49*ribbon(p,ray,float3(0,1.68,-1.85),.426);
            float chips=saturate(1.51*grit.g+1.042*grit.b-1.434*grit.r-.167);
            return (half3(.362,.477,.611)*min(1.18,cool)+half3(.628,.271,.052)*min(1.14,warm))
                   *(u*chips)*saturate(1.-abs(p.y)*.63);
        }
        #endif

        void surf(Input data,inout SurfaceOutputStandard o)
        {
            float3 p=data.worldPos;
            float2 uv=data.fieldCoord.xy;
            half4 metal=tex2D(_MetallicGlossMap,uv);
            half3 grit=tex2D(_ScaleField,uv*1.419+float2(.24,.711)).rgb;
            half3 pigment=tex2D(_MainTex,uv).rgb*_Color.rgb;
            half grime=saturate(data.fieldCoord.z)*_Cavity;
            half cut=saturate(data.fieldCoord.w*1.67);
            half abrasion=saturate(metal.g*2.64-.623+grit.r*.316)*_Reveal;
            half rust=saturate((metal.g-.569)*4.941+1.317*grit.r-.291)*(.074+.647*cut+.117*_Casing);
            half3 raw=lerp(half3(.582,.578,.563),half3(.773,.527,.325),_Trim);
            half3 coat=lerp(pigment,raw,cut*abrasion);
            coat=lerp(coat,half3(.735,.323,.142),rust*_Reveal);
            half etch=saturate((grit.r-.183)*3.74+(metal.g-.49)*1.181);
            half impact=etch*_Casing*saturate(.084+.46*grime+.91*cut);
            coat=lerp(coat,half3(.829,.515,.316),impact);
            coat*=clamp(.748+.511*grit.g-.171*grit.r,.677,1.186)*(1-grime*.463);
            half contact=0;
            float r2=dot(p.xz-float2(0,-1.85),p.xz-float2(0,-1.85));
            half channel=saturate(1.-max(-16.6-p.z,p.z-.237)*.57);
            float spill=exp2(-1.36*abs(p.x)-.694*abs(p.y))*channel;
            float tap=exp2(-.187*r2-.786*max(0,p.y-2.2));
            half3 illumination=(half3(.453,.158,.026)*spill+half3(.354,.114,.018)*tap)
                *lerp(1.,.288,smoothstep(2.39,3.214,p.y));
            half3 glow=illumination*(.22+coat*1.265)*(.746+grit.b*.475);
            half3 normal=UnpackScaleNormal(tex2D(_BumpMap,uv),_BumpScale);
            half gloss=metal.a*_GlossMapScale;
            half alloy=metal.r;
            #if defined(_DECK_GLAZE)
                half2 ground=tex2D(_Contacts,p.xz/52.+.5).rg;
                float balance=smoothstep(.28,2.54,p.y);
                contact=lerp(ground.r,ground.g,balance);
                float isDeck=saturate(1.-min(abs(p.y),abs(p.y-2.85))*.917);
                contact*=isDeck;
                half3 disrupt=tex2D(_ScaleField,uv*.491+float2(.157,.386)).rgb;
                float patina=clamp(.641+.757*grit.b+.674*(disrupt.g-.5),.632,1.372);
                coat*=patina;
                alloy*=.827;
                gloss=saturate(gloss+.11*(grit.g-.5)-.18*grit.r);
                glow+=sheen(p,normal,grit)*patina;
                glow+=half3(.051,.047,.049)*patina;
            #else
                glow+=cut*abrasion*half3(.08,.066,.051);
                glow+=.024*coat;
                glow+=.233*impact*half3(.964,.651,.393);
                glow+=(_Casing*.063+_Stair*.124)*(.521+.82*grit.g-.387*grime);
                alloy*=1.-.212*_Casing;
            #endif
            o.Albedo=coat*(1-contact*.762);
            o.Metallic=lerp(alloy,.78,cut*abrasion)*(1-grime*.216);
            o.Smoothness=saturate(lerp(gloss,.659,cut*abrasion)-.112*grime-.297*contact);
            o.Normal=normal;
            o.Occlusion=saturate((1-.693*grime)*(1-contact*.813));
            o.Emission=glow*(1-contact*.665)*(1-.347*grime);
            o.Alpha=1;
        }
        ENDCG
    }
    Fallback "Standard"
}

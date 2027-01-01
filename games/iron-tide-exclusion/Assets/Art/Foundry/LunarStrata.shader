Shader "Iron Tide/Lunar strata"
{
    Properties
    {
        _Color ("Mineral", Color) = (1,1,1,1)
        _MainTex ("Mineral albedo", 2D) = "white" {}
        [NoScaleOffset] _MetallicGlossMap ("Oxides and surface finish", 2D) = "white" {}
        [NoScaleOffset] _ImpactFines ("Fractures  Minerals  Powder", 2D) = "gray" {}
        [Normal] [NoScaleOffset] _BumpMap ("Fracture normal", 2D) = "bump" {}
        _BumpScale ("Relief", Range(0,2)) = .86
        _GlossMapScale ("Smoothness", Range(0,1)) = .82
        _Basalt ("Exposed bedrock", Range(0,1)) = 0
        [HideInInspector] _Metallic ("Inspector metal", Range(0,1)) = 0
        [HideInInspector] _Glossiness ("Inspector gloss", Range(0,1)) = .13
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
        sampler2D _MainTex, _BumpMap, _MetallicGlossMap, _ImpactFines;
        float4 _MainTex_ST;
        half4 _Color;
        half _BumpScale, _GlossMapScale, _Basalt;

        struct Input { float4 rock; float3 bed; half4 slope; };
        void vert(inout appdata_full v, out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input,o);
            // UV1 comes from the complete assembled surface. X is fine deposit coverage
            // and Y is the seven-direction finite contact integral over the stone field.
            o.rock=float4(TRANSFORM_TEX(v.texcoord.xy,_MainTex),v.texcoord1.xy);
            o.bed=mul(unity_ObjectToWorld,v.vertex).xyz;
            o.slope.xyz=UnityObjectToWorldNormal(v.normal);
            float3 localMeters=mul((float3x3)unity_ObjectToWorld,v.vertex.xyz);
            o.slope.w=smoothstep(46.,62.,length(localMeters.xz));
        }
        void surf(Input IN,inout SurfaceOutputStandard o)
        {
            half3 ore=tex2D(_MainTex,IN.rock.xy).rgb*_Color.rgb;
            half4 finish=tex2D(_MetallicGlossMap,IN.rock.xy);
            half cavity=saturate(IN.rock.w);
            half3 w=abs(IN.slope.xyz);
            w*=w;
            w*=w;
            w/=max(.0001h,w.x+w.y+w.z);
            float3 p=IN.bed*float3(.1321,.1863,.1517);
            // Cross-cut veins of unequal width come from a seamless mineral field.
            // World coordinates vary the surface even where the 18 m bank repeats.
            half3 mineral=tex2D(_ImpactFines,p.zy+float2(.351,.229)).rgb*w.x
                       +tex2D(_ImpactFines,p.xz).rgb*w.y
                       +tex2D(_ImpactFines,p.xy+float2(.617,.041)).rgb*w.z;
            half exposure=saturate(IN.slope.y);
            half fines=saturate(.754h*IN.rock.z+.246h*exposure+.284h*(mineral.b-.5h));
            half cut=mineral.r*(1.-.67h*fines);
            half tone=lerp(.176h+.537h*fines,.561h+.783h*fines,_Basalt);
            // Darker fractured surfaces sit behind the cut. A low-frequency field
            // crosses the UV islands and leaves the sunlit top shelves distinct.
            float2 faultUv=IN.bed.xz*float2(.0364,.0318)+IN.bed.y*float2(.0127,-.0216);
            half3 fracture=tex2D(_ImpactFines,faultUv).rgb;
            half dip=saturate(.54h+.315h*IN.slope.x-.224h*IN.slope.z+.243h*(fracture.g-.5h));
            half windward=lerp(.62h,1.07h,dip);
            half strata=(.784h+.432h*mineral.g)*lerp(1.h,windward*(.694h+.404h*fracture.b),IN.slope.w);
            strata*=1.h-.186h*fracture.r*(1.h-.513h*exposure);
            half3 tint=lerp(half3(.816h,.893h,1.039h),half3(1.012h,1.002h,.987h),fines);
            tint*=lerp(half3(1,1,1),half3(.89h,.962h,1.011h),IN.slope.w);
            o.Albedo=ore*tint*tone*strata*(1.-.423h*cavity-.41h*cut);
            half3 bedNormal=UnpackScaleNormal(tex2D(_BumpMap,IN.rock.xy),_BumpScale);
            float2 grainUv=IN.rock.xy*3.761+float2(.121,.547);
            half3 grainNormal=UnpackScaleNormal(tex2D(_BumpMap,grainUv),.294h+.23h*(1.-fines));
            o.Normal=normalize(half3(bedNormal.xy+grainNormal.xy,max(.003h,bedNormal.z*grainNormal.z)));
            o.Metallic=finish.r*.497h;
            o.Smoothness=saturate(finish.a*_GlossMapScale*(1.-.351h*fines+.211h*(mineral.b-.5h)));
            o.Occlusion=saturate(1.-.596h*cavity-.203h*cut-.15h*IN.slope.w*(1.-exposure));
            o.Alpha=1;
        }
        ENDCG
    }
    FallBack "Standard"
}

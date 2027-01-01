Shader "Iron Tide/Mantle"
{
    Properties
    {
        _MainTex ("Pigment, optical path", 2D) = "white" {}
        _Response ("Normal XY, gloss, metal", 2D) = "gray" {}
        _MantleStatus ("Windup, opened, energy, arc", Vector) = (0,0,1,0)
        _MantleDamage ("Wave, sonar, strike, weak", Vector) = (0,0,0,0)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        LOD 300
        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows addshadow vertex:vert
        #pragma target 3.0
        #include "UnityStandardUtils.cginc"
        sampler2D _MainTex, _Response;
        half4 _MantleStatus,_MantleDamage;
        struct Input
        {
            float4 chart;
            float3 viewDir;
            float3 worldRefl;
            INTERNAL_DATA
        };
        void vert(inout appdata_full v, out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input,o);
            o.chart=float4(v.texcoord.xy,v.texcoord1.xy);
        }
        half role(float tag,half expected)
        {
            return 1.h-step(.4h,abs(tag-expected));
        }
        void surf(Input i,inout SurfaceOutputStandard o)
        {
            half4 coat=tex2D(_MainTex,i.chart.xy);
            half4 surface=tex2D(_Response,i.chart.xy);
            half shell=role(i.chart.z,1.h);
            half ventral=role(i.chart.w,0.h);
            half gold=role(i.chart.z,2.h);
            half tissue=role(i.chart.z,0.h);
            half seam=role(i.chart.z,5.h);
            half eye=role(i.chart.z,6.h);
            half lobes=role(i.chart.z,7.h);
            half bead=role(i.chart.z,8.h);
            half living=seam+eye+lobes+bead;
            half vital=_MantleStatus.z;
            half weak=role(i.chart.w,2.h)+role(i.chart.w,3.h);
            half threat=_MantleStatus.x;
            half unguarded=_MantleStatus.y;
            half reveal=_MantleDamage.y;
            half flash=_MantleDamage.z;
            half ao=lerp(coat.a,1.h,living);
            half2 slope=(surface.rg-.5h)*2.h;
            o.Normal=half3(slope,sqrt(max(.003h,1.h-dot(slope,slope))));
            half facing=saturate(dot(normalize(i.viewDir),o.Normal));
            half edge=1.h-facing;
            // Smooth thin-layer colour shift. Varying platelet thickness is
            // stored in the gloss channel, so the shimmer moves with the shell.
            half phase=12.7h*edge+14.h*surface.b;
            half3 interference=cos(half3(phase,phase+2.0944h,phase+4.1888h));
            half3 film=1.h+interference*(.023h+.059h*edge)*shell;
            half3 pigment=coat.rgb*film*lerp(1.h,half3(1.h,.971h,.926h),shell);
            half3 crest=half3(.105h,.902h,.86h);
            half3 tell=half3(1.h,.36h,.084h);
            half3 exposed=half3(.91h,.208h,.414h);
            half surge=max(threat,_MantleDamage.x);
            half3 tracer=lerp(lerp(crest,exposed,unguarded),tell,surge);
            tracer=lerp(tracer,half3(.22h,.57h,1.h),_MantleStatus.w);
            pigment=lerp(pigment,tracer*coat.a,seam);
            o.Albedo=pigment*(.52h+.48h*ao)*lerp(1.h,.156h+.36h*vital,living)*lerp(.56h,1.h,vital);
            o.Metallic=surface.a;
            o.Smoothness=surface.b*(.53h+.47h*vital);
            o.Occlusion=ao;
            // The pupil is fully dark in the optical mask, even during the pulse.
            half3 optical=coat.rgb*(eye*1.72h+lobes*.834h+bead*1.02h)+tracer*seam*.895h;
            half3 energy=optical*coat.a*vital*(1.h+.64h*surge+.38h*unguarded);
            // Scattered warmth on nested lamellae, transmitted light inside the iris.
            // Keep the aperture black as the animal winds up.
            energy+=coat.rgb*half3(.351h,.369h,.173h)*eye*vital*saturate(2.2h*coat.a);
            // Grazing reflection of the two long inspection strips above
            // the deck. Corneal reflection slides with the view and the pose.
            half3 reflection=normalize(mul((half3x3)UNITY_MATRIX_V,WorldReflectionVector(i,o.Normal)));
            half2 frame=(reflection.xy-half2(-.469h,.542h))*half2(8.8h,5.1h);
            half glint=saturate(1.h-dot(frame,frame));
            half2 spot=(reflection.xy-half2(.577h,-.254h))*half2(13.1h,11.5h);
            half dotLight=saturate(1.h-dot(spot,spot));
            energy+=(glint*glint+.62h*dotLight*dotLight)*eye*vital*step(0.h,reflection.z)*half3(1.h,.93h,.859h);
            half3 sheen=half3(.065h,.074h,.087h)*glint*shell*step(0.h,reflection.z);
            half3 rim=(coat.rgb*(.027h*shell+.163h*gold+.051h*tissue)+sheen+
                coat.rgb*half3(.096h,.082h,.067h)*(shell+gold)*ventral)*ao+edge*edge*(
                half3(.119h,.07h,.039h)*shell+
                .24h*crest*reveal+.064h*tracer*surge)*ao;
            half3 strike=lerp(half3(1.h,.77h,.5h),half3(1.h,.28h,.45h),_MantleDamage.w);
            half3 hit=strike*flash*(.244h+weak*.36h);
            #if !defined(UNITY_COLORSPACE_GAMMA)
                energy*=1.83h;
                rim*=.21h;
                hit*=.53h;
            #endif
            o.Emission=energy+rim*vital+hit;
            o.Alpha=1.h;
        }
        ENDCG
    }
    FallBack "Standard"
}

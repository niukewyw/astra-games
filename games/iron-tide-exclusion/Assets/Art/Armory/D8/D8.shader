Shader "Iron Tide/D8 impact enamel"
{
    Properties
    {
        [NoScaleOffset] _MainTex ("Enamel and contact",2D)="white"{}
        [NoScaleOffset] _Response ("Tangent XY, polish and alloy",2D)="white"{}
        [HideInInspector] _Impact ("Charge, recoil, strike and energized",Vector)=(0,0,0,0)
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
        half4 _Impact;
        struct Input
        {
            float2 uv_MainTex;
            float2 finish;
            float2 ruler;
            float3 worldPos;
            float3 worldNormal;
            INTERNAL_DATA
        };
        void vert(inout appdata_full v,out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input,o);
            o.finish=v.texcoord1.xy;
            // Registered XY from the original 1024 x 1536 side view.
            o.ruler=v.texcoord2.xy*float2(1024,1536)-float2(595.75,1311.75);
        }
        void surf(Input i,inout SurfaceOutputStandard o)
        {
            half4 coat=tex2D(_MainTex,i.uv_MainTex);
            half4 alloy=tex2D(_Response,i.uv_MainTex);
            half2 slope=2.*alloy.xy-1.;
            o.Normal=half3(slope,sqrt(saturate(1.-dot(slope,slope))));
            // Deeper cut surfaces receive less of the broad key. The
            // contact bake follows both moving and fixed parts through LOD.
            half contact=coat.a*coat.a;
            o.Albedo=coat.rgb*(.225+.775*coat.a);
            o.Smoothness=clamp(alloy.b,.178,.83);
            o.Metallic=alloy.a;
            o.Occlusion=contact;
            o.Alpha=1.;
            // Preserve local grain in the shadow of the operator's arm.
            o.Emission=coat.rgb*(.022+.115*alloy.a)*coat.a;
            // Exposed metal carries a warm, darker patina down in the
            // machining valleys. Retain a bright response on the edges.
            half burnish=smoothstep(.50,.80,alloy.a);
            half3 patina=lerp(half3(1.,1.,1.),half3(.924,.882,.837),burnish);
            o.Albedo*=patina;
            o.Occlusion*=1.-.103*burnish;
            half role=i.finish.x;
            half gain=_Impact.x;
            half shock=_Impact.z;
            half3 cyan=half3(.041,.907,.981);
            if(role>.5 && role<2.5)
            {
                half led=saturate(gain*3.-(3.-i.finish.y));
                half on=role>1.5?lerp(1.,led,_Impact.w):1.;
                half glow=saturate(coat.b*.738+coat.g*.463)*(.32+.68*coat.a);
                half3 tint=lerp(cyan,half3(.421,1.,1.),gain*gain);
                tint=lerp(tint,half3(1.14,.553,.081),shock);
                o.Albedo=half3(.012,.018,.019)+coat.rgb*(.066*on);
                o.Occlusion=1.;
                o.Emission=tint*(.023+.963*on)*glow*(.799+.46*gain+.26*shock);
                o.Smoothness=lerp(.318,.58,on);
                o.Metallic=.065;
            }
            else if(role>2.5 && role<3.5)
            {
                // Brushed disk. The spindle is fixed to the cheek, even when
                // the spring is winding the emissive arcs past the windows.
                float r=length(i.ruler);
                float2 a=i.ruler/max(1.,r);
                half wedge=(a.x*a.y)*.288*smoothstep(0.,14.,r);
                half groove=cos(r*2.571)*saturate(1.-fwidth(r)*.74);
                o.Albedo*=half3(.879,.821,.795);
                o.Occlusion*=.823;
                o.Smoothness=clamp(o.Smoothness-.091,.48,.714);
                o.Emission+=coat.rgb*(.098+wedge+.062*groove);
                o.Emission+=cyan*.21*gain*smoothstep(27.,41.,r);
            }
            else if(role>3.5 && role<4.5)
            {
                o.Albedo*=1.073;
                half edge=saturate((-i.ruler.x-434.)*.012);
                o.Emission+=lerp(cyan,half3(1.12,.569,.177),shock)*
                        (.145*gain+.515*shock+.174*_Impact.y)*edge*coat.a;
            }
            else if(role>4.5)
            {
                o.Albedo*=half3(.849,.892,.965);
                o.Occlusion*=.91;
            }
            else
            {
                float radius=length(i.ruler);
                // Matte seal and light seats below the spokes. Follow the recess
                // itself, well below the height of the polished outer rim.
                half liner=(1.-smoothstep(.142,.261,coat.r))*(1.-smoothstep(.23,.48,alloy.a));
                half seat=liner*(1.-smoothstep(143.,148.,radius))*smoothstep(60.,68.,radius);
                o.Occlusion*=1.-.65*seat;
                o.Albedo*=1.-.49*seat;
                o.Smoothness=lerp(o.Smoothness,.242,seat);
                half wave=saturate(1.-abs(radius-66.-(1.-shock)*172.)*.023);
                o.Emission+=shock*cyan*wave*coat.a*.216;
                half enamel=saturate((coat.r-coat.b-.308)*2.2)*(1.-alloy.a);
                o.Emission+=coat.rgb*half3(.238,.171,.063)*enamel;
                half copper=burnish*smoothstep(.174,.401,coat.r-coat.b)*smoothstep(208.,220.,i.ruler.x);
                o.Smoothness+=.074*copper;
                o.Occlusion*=1.-.255*copper;
                // Reduce cool sky wash on the dielectric safety coating.
                o.Occlusion*=1.-.34*enamel;
                o.Albedo*=lerp(half3(1.,1.,1.),half3(1.,.976,.626),enamel);
            }
        }
        ENDCG
    }
    Fallback "Standard"
}

Shader "Iron Tide/Field transducer"
{
    Properties
    {
        [NoScaleOffset] _MainTex ("Enamel, metal and contact",2D)="white"{}
        [NoScaleOffset] _Response ("XY normals, polish and alloy",2D)="white"{}
        [HideInInspector] _Reading ("Travel, lit lamps, ring and idle",Vector)=(0,5,0,1)
        [HideInInspector] _Ticker ("Unpaused seconds",Float)=0
        [HideInInspector] _Inductor ("A4",Float)=0
        [HideInInspector] _FieldMesh ("Distant wall",Float)=0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "DisableBatching"="True" }
        LOD 235
        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows addshadow vertex:vert
        #pragma target 3.5
        #include "UnityCG.cginc"
        sampler2D _MainTex, _Response;
        float4 _Reading;
        float _Ticker;
        half _Inductor, _FieldMesh;
        struct Input
        {
            float2 uv_MainTex;
            float2 finish;
            float2 sheet;
            float3 worldPos;
            float3 worldNormal;
            INTERNAL_DATA
        };
        void vert(inout appdata_full v,out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input,o);
            o.finish=v.texcoord1.xy;
            // Rest ruler in 0.092 mm units remains attached to the rest point of a fin.
            o.sheet=(v.texcoord2.xy-.5)*1254.;
        }
        void surf(Input i,inout SurfaceOutputStandard o)
        {
            half4 coat=tex2D(_MainTex,i.uv_MainTex);
            half4 alloy=tex2D(_Response,i.uv_MainTex);
            half2 slope=2.*alloy.xy-1.;
            o.Normal=half3(slope,sqrt(saturate(1.-dot(slope,slope))));
            o.Albedo=coat.rgb*(.51+.49*coat.a);
            o.Smoothness=alloy.b;
            o.Metallic=alloy.a;
            o.Occlusion=coat.a;
            o.Emission=coat.rgb*(.019+.126*alloy.a)*coat.a;
            o.Alpha=1;
            half id=i.finish.x;
            half open=_Reading.x;
            half beat=_Reading.z;
            half idle=_Reading.w;
            if(_Inductor<.5)
            {
                // A dark, porous surround absorbs more fill than the painted
                // wing edges. Keep the yellow pigment under a cool work light.
                half enamel=saturate((coat.g-coat.b)*2.05);
                half absorb=lerp(.771,.972,enamel);
                o.Albedo*=absorb;
                o.Emission*=absorb;
                o.Occlusion*=lerp(.84,.94,enamel);
            }
            half3 signal=lerp(half3(.462,.742,.002),half3(.028,.814,1.083),_Inductor);
            if((id>.5 && id<2.5) || id>9.5)
            {
                bool bar=id>1.5 && id<2.5;
                half on=bar?step(i.finish.y-.45,_Reading.y):1;
                half value=lerp(max(coat.g,coat.r),max(coat.b,coat.g)*.44+coat.g*.56,_Inductor);
                half glow=(.115+.974*value)*(.69+.328*coat.a);
                if(_Inductor<.5 && !bar)glow*=.795;
                half power=lerp(.135,1.,idle);
                // A spent window turns dark even if a box light hits the housing.
                o.Occlusion=1;
                o.Albedo=lerp(half3(.017,.023,.024),coat.rgb*.102,on);
                o.Metallic=.112*on;
                o.Smoothness=.341+.193*on;
                half ring=bar?.66:1.;
                half3 light=signal*glow*power*(1.068+.086*open+.36*beat*ring);
                light+=half3(.234,.142,.199)*(beat+.26*_Inductor)*glow*ring;
                o.Emission=lerp(half3(.009,.017,.015),light,on);
            }
            if(id>2.5 && id<3.5)
            {
                // The near coil has real turns. Its distant wall integrates
                // the two banks once the copper pitch is subpixel.
                half edge=abs(i.sheet.y-26.);
                half zone=exp2(-edge*.018);
                half twist=lerp(1.,.705,_FieldMesh);
                half heating=.483+.167*open+.297*beat+.05*sin(_Ticker*3.2-edge*.031)*open;
                half3 normal=normalize(WorldNormalVector(i,o.Normal));
                float3 eye=normalize(lerp(_WorldSpaceCameraPos.xyz-i.worldPos,UNITY_MATRIX_V[2].xyz,unity_OrthoParams.w));
                half fres=saturate(dot(normal,eye));
                o.Albedo*=.49*twist;
                o.Smoothness=lerp(.512,.43,_FieldMesh);
                half broad=exp2(-.0027*abs(i.sheet.x));
                half centre=exp2(-.033*abs(abs(i.sheet.x)-54.-edge*.062));
                half streak=.411+.835*centre+.147*broad;
                half coil=cos(.628319*edge)*saturate(1.-fwidth(edge)*.18)*_FieldMesh;
                o.Albedo*=.875+.123*coil;
                o.Emission+=half3(1.85,.69,.167)*(.135+.865*fres)*streak*twist*heating*idle*(1.+.36*coil);
                o.Emission+=half3(.034,.082,.381)*zone*(.62+beat);
            }
            if(id<.5 && _Inductor<.5 && i.sheet.y>96.)
                o.Smoothness=min(o.Smoothness,.607);
            if(id>4.5 && id<5.5)
                o.Emission+=half3(.018,.051,.197)*(.73+.31*beat);
            if(id>5.5 && id<8.5)
            {
                // The acoustic impulse moves out from the moving centre dome.
                float radius=length(i.sheet-float2(-2.25,12));
                half wave=saturate(1.-abs(radius-51.-(1.-beat)*213.)*.021);
                o.Emission+=signal*beat*(.04+.315*wave)*open;
                o.Emission+=half3(.042,.027,.009)*coat.a;
                o.Smoothness=clamp(o.Smoothness,.36,.661);
            }
        }
        ENDCG
    }
    Fallback "Standard"
}
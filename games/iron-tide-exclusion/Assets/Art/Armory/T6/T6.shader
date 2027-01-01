Shader "Iron Tide/T6 return shield"
{
    Properties
    {
        [NoScaleOffset] _MainTex("Ceramic, metal, contact and light pipe",2D)="white"{}
        [NoScaleOffset] _Response("Tangent XY, smoothness and metallic",2D)="white"{}
        [NoScaleOffset] _Caustic("Suspended particles and flow",2D)="white"{}
        [HideInInspector] _FaceRight("Face right",Vector)=(-1,0,0,0)
        [HideInInspector] _FaceUp("Face north",Vector)=(0,1,0,0)
        [HideInInspector] _Guard("Extension, lit bars, impact and release",Vector)=(0,6,0,0)
        [HideInInspector] _FlowTime("Unpaused seconds",Float)=0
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
        sampler2D _MainTex,_Response,_Caustic;
        half4 _Guard;
        float4 _FaceRight,_FaceUp;
        float _FlowTime;
        struct Input
        {
            float2 uv_MainTex;
            float2 channel;
            float2 iris;
            float3 worldPos;
            float2 wall;
        };
        void vert(inout appdata_full v,out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input,o);
            o.channel=v.texcoord1.xy;
            o.iris=v.texcoord2.xy;
            float3 forward=cross(_FaceUp.xyz,_FaceRight.xyz);
            o.wall=float2(dot(forward,v.normal),dot(_FaceUp.xyz,v.normal));
        }
        // Reflection of three light strips in the rounded retaining cap.
        // Work in the local frame of the outside face. No lamp appears in
        // the paint, and the view ray can cross the meniscus on either side.
        half window(float3 ray,float3 dir,float2 extent,half roll)
        {
            float3 centre=normalize(dir);
            float3 right=normalize(cross(float3(0,1,0),centre));
            float3 up=cross(centre,right);
            float2 p=float2(dot(right,ray),dot(up,ray));
            float2 local=abs(float2(p.x+roll*p.y,p.y-roll*p.x))/extent;
            float edge=max(local.x,local.y);
            return (1-smoothstep(.74,1.11,edge))*step(.6,dot(ray,centre))+
                .112*exp2(-.247*dot(local,local))*saturate(dot(ray,centre));
        }
        half3 insideLens(Input i,half surge,half heat)
        {
            float3 eye=normalize(lerp(_WorldSpaceCameraPos.xyz-i.worldPos,UNITY_MATRIX_V[2].xyz,unity_OrthoParams.w));
            float3 local=UnityWorldToObjectDir(eye);
            float2 gaze=float2(dot(local,_FaceRight.xyz),dot(local,_FaceUp.xyz));
            float side=dot(local,cross(_FaceUp.xyz,_FaceRight.xyz));
            float2 p=i.iris*2-1;
            float z=dot(p,p);
            float rim=saturate(1-z);
            float3 dome=normalize(float3(.246*p,sqrt(max(.019,1-.969*z))));
            float3 ray=reflect(-float3(gaze,side),dome);
            half3 catchLight=window(ray,float3(-.428,.493,.742),float2(.175,.097),-.24)*half3(.783,.93,.845)
                +window(ray,float3(.542,.489,.684),float2(.077,.172),.22)*half3(.492,.73,.657)
                +window(ray,float3(-.221,.264,.939),float2(.036,.032),-.495)*half3(.805,.697,.413);
            // Independent suspended layer and flow depth, locked to the same
            // lens aperture. Use view parallax for the gas, then push the
            // faster layer out along the curvature during a parry.
            float2 uv=i.iris-gaze*.085*rim;
            float time=_FlowTime;
            float2 vortex=float2(-p.y,p.x);
            half4 film=tex2D(_Caustic,uv+vortex*rim*(.025*sin(.541*time)+.139*heat+.211*surge));
            float flow=(film.a-.475);
            float phase=sin(.773*time+flow*9+p.x*2.4);
            float2 warp=(vortex*phase+flow*float2(.52,-.39))*(.016+.034*heat);
            half3 tide=tex2D(_Caustic,uv+rim*(warp+gaze*.039-p*.098*surge)).rgb;
            half3 shell=lerp(tide,film.rgb,.274);
            half band=exp2(-390*pow(abs(sqrt(z)-.898+.025*flow),2));
            shell+=half3(.082,.171,.13)*band*(.51+heat);
            shell+=half3(.054,.186,.132)*shell.g*(.23+flow)*phase;
            shell=lerp(shell,half3(.546,1,.925)*(.34+shell.g),.43*heat);
            half tideRing=saturate(1-abs(frac(1.71*sqrt(z)+2.48*surge)-.5)*9);
            shell+=surge*half3(.13,.291,.234)*(.65+tideRing);
            return shell+catchLight;
        }
        void surf(Input i,inout SurfaceOutputStandard o)
        {
            half4 coat=tex2D(_MainTex,i.uv_MainTex);
            half4 info=tex2D(_Response,i.uv_MainTex);
            half2 slope=info.xy*2-1;
            o.Normal=half3(slope,sqrt(saturate(1-dot(slope,slope))));
            half id=i.channel.x;
            half3 mint=half3(.394,.951,.555);
            half heat=saturate(_Guard.x*_Guard.y/6);
            half surge=max(_Guard.z,_Guard.w);
            half3 energy=lerp(mint,half3(.714,1.085,.923),.63*heat+.37*surge);
            o.Albedo=coat.rgb*(.49+.52*coat.a);
            o.Occlusion=coat.a;
            o.Smoothness=info.b;
            o.Metallic=info.a;
            o.Emission=coat.rgb*(.018+.114*info.a)*coat.a;
            if(id>.5 && id<1.5)
            {
                o.Albedo*=.18;
                o.Emission=energy*(.166+.814*coat.a)*(.98+.09*_Guard.x+.13*surge)
                    +half3(.197,.112,.131)*coat.a*coat.a;
                o.Occlusion=1;
            }
            UNITY_BRANCH
            if(id>1.5 && id<2.5)
            {
                o.Albedo*=.043;
                o.Metallic=.08;
                o.Smoothness=.837;
                o.Emission=insideLens(i,surge,heat)*.919;
                o.Occlusion=1;
            }
            if(id>2.5 && id<3.5)
            {
                half on=step(i.channel.y-.49,_Guard.y);
                half soft=smoothstep(.42,.997,abs(i.wall.x));
                half3 light=energy*(.361+.549*soft)+half3(.134,.079,.056)*soft;
                o.Albedo=half3(.045,.085,.073)*(.827+.31*soft);
                o.Emission=lerp(half3(.011,.029,.029),light,on);
                o.Occlusion=1;
                o.Metallic=.133;
                o.Smoothness=.45+.193*on;
            }
            if(id>3.5)
                o.Emission+=mint*(.095+.119*heat+.203*surge);
            o.Alpha=1;
        }
        ENDCG
    }
    Fallback "Standard"
}

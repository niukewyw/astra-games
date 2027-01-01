Shader "Iron Tide/Capture plate"
{
    Properties
    {
        [NoScaleOffset] _MainTex ("Paint, contact", 2D) = "white" {}
        [NoScaleOffset] _Milling ("Slope, gloss and metal", 2D) = "gray" {}
        [NoScaleOffset] _Ink ("A B C", 2D) = "black" {}
        [HideInInspector] _Sector ("Sector stencil", Vector) = (1,0,0,0)
        [HideInInspector] _Status ("Progress, inside, contested, time", Vector) = (0,0,0,0)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        LOD 240
        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows vertex:vert
        #pragma target 3.5
        #include "UnityCG.cginc"
        sampler2D _MainTex, _Milling, _Ink;
        float4 _Status, _Sector;
        struct Input
        {
            float2 uv_MainTex;
            float2 tag;
        };
        void vert(inout appdata_full v,out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input,o);
            o.tag=v.texcoord1.xy;
        }
        void surf(Input i,inout SurfaceOutputStandard o)
        {
            float2 uv=i.uv_MainTex;
            half4 coat=tex2D(_MainTex,uv);
            half4 metal=tex2D(_Milling,uv);
            half2 normal=metal.xy*2-1;
            float2 p=uv-.5;
            half role=round(i.tag.x);
            half glass=1-step(.5,abs(role-3));
            half rubber=1-step(.5,abs(role-1));
            half stencil=dot(tex2D(_Ink,p*(1.204/.660)+.5).rgb,_Sector.xyz)*rubber;
            half grain=saturate(.68h+.83h*coat.r+.12h*metal.z);
            half3 stock=lerp(coat.rgb,half3(.82,.781,.702)*grain,stencil);
            // Hold dark rubber and sockets against the hot sky reflections in Forge.
            half recess=1-step(.5,abs(role-6));
            stock*=lerp(1,.88,rubber*(1-stencil));
            stock+=half3(.16,.142,.125)*recess*saturate((coat.a-.65)*3.5);
            o.Normal=half3(normal,sqrt(saturate(1-dot(normal,normal))));
            o.Metallic=metal.w;
            o.Smoothness=metal.z-rubber*.085;
            o.Occlusion=coat.a;
            o.Albedo=stock*(.49h+.51h*coat.a);
            // Passive light in the track and in the engraved projector panel.
            // The four key lights remain distinct for colour-independent warnings.
            half id=round(i.tag.y);
            half key=1-step(.5,abs(id-6*round(id/6)));
            half parked=1-step(.0001,_Status.x+_Status.y);
            half filled=saturate(24*_Status.x-id);
            half3 idle=half3(.236,.55,.48);
            half3 active=lerp(half3(.086,.718,.951),half3(.126,1,.643),_Status.y);
            half3 pulse=lerp(active*(.034+.966*filled),idle,parked);
            half alert=.82h+.16h*sin(_Status.w*5.2);
            half3 blocked=half3(1,.277,.049)*alert*(.045+.61*filled+.68*key);
            half tr=lerp(.21,1,saturate((coat.a-.49)*1.93));
            half3 led=lerp(pulse,blocked,_Status.z)*tr*(.48+1.01*coat.g);
            half3 bounce=stock*(.085+.185*metal.a+.16*stencil)*coat.a;
            o.Emission=lerp(bounce,led,glass);
        }
        ENDCG
    }
    Fallback "Diffuse"
}

Shader "Iron Tide/Pressure laminate"
{
    Properties
    {
        [NoScaleOffset] _Wear ("Condensate",2D) = "gray" {}
        [NoScaleOffset] _Sea ("Surface",2D) = "gray" {}
    }
    SubShader
    {
        Tags { "Queue"="Transparent+20" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Pass
        {
            ZWrite Off Blend SrcAlpha OneMinusSrcAlpha
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _Wear,_Sea;
            float _BathyalTime;
            struct Vary
            {
                float4 screen:SV_POSITION;
                float3 world:TEXCOORD0;
                half3 n:TEXCOORD1;
                float2 uv:TEXCOORD2;
            };
            Vary vert(appdata_base v)
            {
                Vary o;
                o.screen=UnityObjectToClipPos(v.vertex);
                o.world=mul(unity_ObjectToWorld,v.vertex).xyz;
                o.n=UnityObjectToWorldNormal(v.normal);
                o.uv=v.texcoord.xy;
                return o;
            }
            half4 frag(Vary i):SV_Target
            {
                half3 eye=normalize(_WorldSpaceCameraPos-i.world);
                half3 n=normalize(i.n);
                float3 r=reflect(-eye,n);
                half rim=pow(1.-saturate(dot(n,eye)),4.);
                half4 age=tex2D(_Wear,i.uv*.212);
                half hatch=step(i.world.z,-24.4)*step(i.world.y,3.);
                float t=_BathyalTime*.0093;
                half wave=tex2D(_Sea,i.uv*.059+float2(.833*t,.341*t)).r;
                half3 tint=lerp(half3(.029,.195,.232),half3(.426,.884,.922),saturate(.38+r.y+rim));
                tint+=half3(.589,.49,.37)*(age.b+.131*wave);
                half band=exp2(-abs(r.y+.087)*22.);
                tint+=half3(.259,.175,.112)*band;
                half trace=saturate(age.a-.33)*.068+age.b*.139;
                half3 port=half3(.019,.173,.173)+wave*.109+half3(.093,.119,.102)*band;
                return half4(lerp(tint,port,hatch),saturate(.027+trace+rim*.324+hatch*.266));
            }
            ENDCG
        }
    }
}

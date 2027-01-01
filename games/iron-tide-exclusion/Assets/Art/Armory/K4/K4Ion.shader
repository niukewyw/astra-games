Shader "Iron Tide/K4 ion lamp"
{
    Properties
    {
        _Color("Ion tint",Color)=(.025,.98,.945,1)
        _Discharge("Discharge",Range(0,1))=0
        [HideInInspector] _Star("Nucleus",Range(0,1))=0
        [HideInInspector] _Unit("Metric radius",Float)=1
    }
    SubShader
    {
        Tags {"Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" "DisableBatching"="True"}
        LOD 130
        ZTest LEqual
        Cull Back
        CGINCLUDE
        #include "UnityCG.cginc"
        half4 _Color;
        float _Star,_Discharge,_Unit;
        struct Link
        {
            float4 v:SV_POSITION;
            float3 axis:TEXCOORD0;
            float3 eye:TEXCOORD1;
            float3 surface:TEXCOORD2;
        };
        Link emitPoint(appdata_base v,float offset)
        {
            Link o;
            float4 p=v.vertex+float4(v.normal*(offset/_Unit),0);
            o.v=UnityObjectToClipPos(p);
            o.axis=UnityObjectToWorldNormal(v.normal);
            o.surface=v.normal;
            o.eye=WorldSpaceViewDir(p);
            return o;
        }
        ENDCG
        Pass
        {
            Name "Emitter"
            ZWrite On
            Blend Off
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vertex
            #pragma fragment ceramic
            Link vertex(appdata_base v){return emitPoint(v,0);}
            half4 ceramic(Link i):SV_Target
            {
                float3 n=normalize(i.axis);
                half f=saturate(dot(n,normalize(i.eye)));
                float t=_Time.y;
                // Anchor the mottled core to the sphere. Suppress features
                // smaller than a pixel as the operator steps away.
                float3 p=normalize(i.surface);
                float density=max(length(ddx(p)),length(ddy(p)));
                float detail=1-smoothstep(.08,.34,density);
                float folds=sin(p.x*8.5+p.y*4.2+t*.67)+cos(11.7*p.z-5.3*p.x-.95*t);
                float cells=sin(p.x*13+t+p.z*4+folds)*sin(p.z*16+p.y*9.7+t*.83)*cos(15*p.y+p.x*6-t);
                half edge=pow(1-f,2);
                half filaments=smoothstep(.56,.99,abs(cells*1.7+folds*.23));
                half hot=.56h+.28h*edge+detail*(.17h*cells+.24h*filaments);
                half3 star=_Color.rgb*(hot+_Discharge*.51)+half3(.15,.21,.29)*edge;
                half3 pilot=_Color.rgb*(.19h+f*.61h)+half3(.62,.67,.58)*pow(f,17);
                return half4(lerp(pilot,star,_Star),1);
            }
            ENDCG
        }
        Pass
        {
            Name "Lens scatter"
            ZWrite Off
            Blend One One
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex shell
            #pragma fragment aura
            Link shell(appdata_base v){return emitPoint(v,.0015+.025*_Star);}
            half4 aura(Link i):SV_Target
            {
                float3 n=normalize(mul((float3x3)UNITY_MATRIX_V,normalize(i.axis)));
                float f=saturate(dot(normalize(i.axis),normalize(i.eye)));
                float s=atan2(n.y,n.x+1e-5);
                float rays=pow(abs(sin(17*s+.33*sin(13*s)+.12*_Time.y)),12);
                float value=pow(f,6)*(.119+_Star*(.068+.26*rays)+_Discharge*.37);
                // Let the textured face show through the central scatter.
                value*=1-_Star*.92*smoothstep(.927,.965,f);
                return half4(_Color.rgb*value,0);
            }
            ENDCG
        }
    }
}

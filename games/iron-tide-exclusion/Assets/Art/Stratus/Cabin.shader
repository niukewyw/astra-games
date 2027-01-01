Shader "Iron Tide/Stratus gallery glass"
{
    Properties
    {
        _Tint ("Blue laminate", Color) = (.082,.252,.319,.71)
        [NoScaleOffset] _Wear ("Fleck", 2D) = "gray" {}
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Pass
        {
            ZWrite Off Blend SrcAlpha OneMinusSrcAlpha
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _Wear;
            half4 _Tint;
            struct Vary
            {
                float4 screen:SV_POSITION;
                float3 view:TEXCOORD0;
                half3 n:TEXCOORD1;
                float2 uv:TEXCOORD2;
            };
            Vary vert(appdata_base v)
            {
                Vary o;
                o.screen=UnityObjectToClipPos(v.vertex);
                o.view=WorldSpaceViewDir(v.vertex);
                o.n=UnityObjectToWorldNormal(v.normal);
                o.uv=v.texcoord.xy;
                return o;
            }
            half4 frag(Vary i):SV_Target
            {
                half3 eye=normalize(i.view);
                half3 n=normalize(i.n);
                float3 r=reflect(-eye,n);
                half rim=pow(1.-saturate(dot(n,eye)),4.);
                half cloud=smoothstep(-.22,.321,r.y);
                half4 age=tex2D(_Wear,i.uv/1.76);
                half3 reflection=lerp(half3(.094,.168,.189),half3(.559,.781,.893),cloud);
                half3 window=lerp(_Tint.rgb,reflection,rim*.683+.266*age.g);
                window+=half3(.042,.054,.031)+half3(.271,.415,.385)*age.b;
                window+=half3(.221,.198,.145)*exp2(-abs(r.y+.083)*16.);
                return half4(window,saturate(_Tint.a-.134+rim*.22));
            }
            ENDCG
        }
    }
}

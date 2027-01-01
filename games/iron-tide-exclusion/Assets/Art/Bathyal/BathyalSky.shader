Shader "Iron Tide/Abyssal light"
{
    Properties
    {
        [NoScaleOffset] _Trench ("Sunward canyon", 2D) = "black" {}
        [NoScaleOffset] _Sea ("Swells", 2D) = "black" {}
    }
    SubShader
    {
        Tags { "RenderType"="Background" "Queue"="Background" "PreviewType"="Skybox" }
        Cull Off ZWrite Off
        Pass
        {
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _Trench,_Sea;
            float _BathyalTime;
            struct Vary { float4 pos:SV_POSITION; float3 ray:TEXCOORD0; };
            Vary vert(float4 p:POSITION)
            {
                Vary o;
                o.pos=UnityObjectToClipPos(p);
                o.ray=p.xyz;
                return o;
            }
            half4 frag(Vary i):SV_Target
            {
                float t=_BathyalTime;
                float3 v=normalize(i.ray);
                // Correct for travel within the dome. Background at finite
                // radius slides relative to the frame and near marine life.
                float3 eye=(_WorldSpaceCameraPos-float3(0,1.62,-15.));
                float L=dot(eye,v);
                float hit=sqrt(max(1.,13225.-dot(eye,eye)+L*L))-L;
                float3 ray=normalize(eye+v*hit);
                float az=atan2(ray.x,ray.z)/UNITY_PI;
                float elev=asin(ray.y);
                float phase=az*2.+.536+.067*sin(az*UNITY_PI*4.)+.023*(cos(2.*UNITY_PI*az)-1.);
                float u=1.-abs(frac(phase*.5)*2.-1.);
                float h=.313+elev*1.46;
                // Planar flow in metres near the free surface. The portrait
                // covers only the sunward part. At the zenith use just waves.
                float depth=max(4.,42.-eye.y);
                float2 sea=eye.xz+v.xz*(depth/max(.221,v.y));
                half4 shift=tex2D(_Sea,(sea+float2(-.416,.097)*t)*.021);
                half4 spark=tex2D(_Sea,sea*float2(.048,.093)+float2(.017,-.023)*t+.016*shift.ra);
                float shine=smoothstep(.696,.991,h);
                float2 uv=float2(u,h)+shine*float2(.018,.021)*(float2(shift.a,spark.a)-.5);
                half3 colour=tex2D(_Trench,saturate(uv)).rgb*half3(.774,1.012,1.036);
                half contrast=saturate((shift.a+spark.b*.38+shift.r*.37-.27)*1.5);
                half3 cap=lerp(half3(.002,.531,.607),half3(.16,.886,.95),contrast);
                half pinch=pow(saturate(shift.r+spark.g-.031),2.4);
                cap+=pinch*half3(.736,.549,.469);
                colour+=shine*half3(.553,.263,.181)*pow(saturate(shift.g+spark.r-.248),2.86);
                colour+=half3(.001,.124,.11)*smoothstep(.391,.619,h)*(1.-shine);
                colour=lerp(colour,cap,smoothstep(.904,1.14,h));
                colour=lerp(half3(.004,.056,.124),colour,smoothstep(-.333,.109,h));
                float glare=pow(saturate(dot(ray,normalize(float3(-.484,.437,1.)))),90.);
                float streak=dot(v.xz,float2(.879,.362))/max(.039,length(v.xz));
                half w=tex2D(_Sea,float2(streak*.98+.003*t,elev*.181)).a;
                colour+=half3(.082,.092,.074)*glare*(.158+1.439*w);
                colour+=half3(.062,.137,.123)*pow(w,3.)*smoothstep(-.114,.485,ray.y);
                return half4(colour,1.);
            }
            ENDCG
        }
    }
}

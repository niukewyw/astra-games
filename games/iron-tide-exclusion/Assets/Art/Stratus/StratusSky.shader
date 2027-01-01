Shader "Iron Tide/Stratus cloud belt"
{
    Properties
    {
        [NoScaleOffset] _Band ("Cumulus band", 2D) = "white" {}
        _Limb ("Planet centre and apparent radius", Vector) = (-.5439217,.464154,.69907814,.3393654)
        _Spin ("Wind", Float) = 0.00041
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
            sampler2D _Band;
            float4 _Limb;
            float _Spin;
            struct Vary { float4 pos:SV_POSITION; float3 ray:TEXCOORD0; };
            Vary vert(float4 p:POSITION)
            {
                Vary o;
                o.pos=UnityObjectToClipPos(p);
                o.ray=p.xyz;
                return o;
            }
            float hash(float3 p)
            {
                p=frac(p*float3(.1731,.1393,.1117));
                p+=dot(p,p.zxy+17.119);
                return frac((p.y+p.x)*p.z);
            }
            float swell(float3 p)
            {
                float3 i=floor(p);
                float3 w=frac(p);
                w=w*w*(3.-2.*w);
                float4 a=float4(hash(i),hash(i+float3(1,0,0)),hash(i+float3(0,1,0)),hash(i+float3(1,1,0)));
                i.z+=1.;
                float4 b=float4(hash(i),hash(i+float3(1,0,0)),hash(i+float3(0,1,0)),hash(i+float3(1,1,0)));
                float4 c=lerp(a,b,w.z);
                return lerp(lerp(c.x,c.y,w.x),lerp(c.z,c.w,w.x),w.y);
            }
            half4 frag(Vary i):SV_Target
            {
                float3 ray=normalize(i.ray);
                float theta=atan2(ray.x,ray.z+.000001);
                float latitude=asin(clamp(ray.y,-.999999,.999999));
                // The painted cloud band wraps horizontally. Horizon, zenith
                // and nadir stay stable across both horizontal sight lines.
                float s=theta*.31830989+.083*sin(theta*2.)+.023*sin(theta*3.)+_Spin*_Time.y;
                float u=frac(s+.475)*.829+.171;
                float v=.365+latitude*.998+.018*ray.z+.009*sin(4.*theta)+.003*ray.x;
                float fade=smoothstep(.693,1.018,v);
                float2 q=float2(u,saturate(v));
                float2 gradX=clamp(ddx(q),-.006,.006);
                float2 gradY=clamp(ddy(q),-.006,.006);
                half3 sky=tex2Dgrad(_Band,q,gradX,gradY).rgb;
                half3 crosswind=tex2Dgrad(_Band,float2(u-.829,q.y),gradX,gradY).rgb;
                sky=lerp(sky,crosswind,smoothstep(.83,1.,u));
                sky=lerp(sky,sky*half3(1.023,.972,.941)+half3(.014,.013,.03),.61);
                sky*=1.-.076*smoothstep(.063,.31,latitude);
                sky=lerp(sky,sky*half3(1.082,1.022,.987),smoothstep(.186,.436,v)*(1.-smoothstep(.389,.517,v)));
                half3 azure=lerp(half3(.301,.54,.825),half3(.066,.219,.493),smoothstep(.391,1.038,latitude));
                half3 colour=lerp(sky,azure,fade);
                colour=lerp(half3(.197,.246,.434),colour,smoothstep(-.575,.045,v));
                // Distinct upper limb is an analytical sphere, locked to a
                // direction in the atmosphere and seen through haze.
                float3 planet=normalize(_Limb.xyz);
                float d=dot(planet,ray);
                float3 tang=ray*d-planet;
                float rho=length(tang)/_Limb.w;
                float derivative=clamp(fwidth(rho),.0007,.028);
                if(d>.86 && rho<1.21)
                {
                    float3 surface=tang/_Limb.w-ray*sqrt(saturate(1.-rho*rho));
                    float3 light=normalize(float3(.827,.489,.283));
                    float shade=saturate(dot(normalize(surface),light)*.881+.172);
                    float3 p=surface*11.72;
                    p+=3.77*float3(swell(p),swell(p+26.4),swell(p+16.1));
                    float air=swell(p*.931)*.46+swell(p*3.31)*.28+swell(p*7.13)*.17+swell(p*23.91)*.09;
                    float stria=sin(surface.y*104.+air*14.+surface.x*6.);
                    float vapour=saturate((air+.066*stria-.262)*2.1);
                    float rim=exp2(-abs(1.-rho)*62.);
                    half3 crust=lerp(half3(.517,.631,.813),half3(1.,.752,.612),shade);
                    crust=lerp(crust,lerp(half3(.764,.832,.953),half3(1.,.977,.941),shade),vapour*.704);
                    float coverage=1.-smoothstep(1.-derivative,1.+derivative,rho);
                    colour=lerp(colour,crust,coverage*saturate(.353+.479*shade+.094*rim));
                    colour+=half3(1.,.581,.329)*rim*(.045+.481*shade);
                    colour+=half3(.725,.374,.139)*exp2(-abs(1.-rho)*197.)*shade;
                }
                float glow=pow(saturate(dot(ray,normalize(float3(1.19,.944,.869)))),89.);
                return half4(colour+half3(.72,.561,.343)*glow,1);
            }
            ENDCG
        }
    }
}

Shader "Iron Tide/Caldera orbital night"
{
    Properties
    {
        _Planet ("Moon centre and sine radius", Vector) = (-.450, .199, 1, .0768)
        _Dusk ("Horizon",Color) = (.139,.199,.351,1)
        _Night ("Zenith",Color) = (.009,.056,.139,1)
    }
    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" }
        Cull Off ZWrite Off
        Pass
        {
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            struct Varying { float4 pos:SV_POSITION; float3 ray:TEXCOORD0; };
            Varying vert(float4 pos:POSITION)
            {
                Varying o;
                o.pos = UnityObjectToClipPos(pos);
                o.ray = pos.xyz;
                return o;
            }
            float4 _Planet;
            half4 _Night, _Dusk;
            float hash(float3 p)
            {
                p = frac(p * float3(.1271,.1137,.1237));
                p += dot(p.yzx,p+27.81);
                return frac((p.x+p.z)*p.y);
            }
            float noise3(float3 p)
            {
                float3 i=floor(p);
                float3 f=frac(p);
                f=f*f*(3-2*f);
                float4 a=float4(hash(i),hash(i+float3(1,0,0)),hash(i+float3(0,1,0)),hash(i+float3(1,1,0)));
                i.z+=1;
                float4 b=float4(hash(i),hash(i+float3(1,0,0)),hash(i+float3(0,1,0)),hash(i+float3(1,1,0)));
                float4 c=lerp(a,b,f.z);
                return lerp(lerp(c.x,c.y,f.x),lerp(c.z,c.w,f.x),f.y);
            }
            float stars(float3 ray,float freq,float cutoff,float size)
            {
                // Scatter points in cells on a spherical shell. A derivative
                // footprint keeps the small points from scintillating.
                float3 m=abs(ray);
                float2 p;
                if (m.z>max(m.x,m.y)) p=ray.xy/m.z+sign(ray.z)*float2(9.,2.);
                else if (m.x>m.y) p=ray.zy/m.x+sign(ray.x)*float2(6.,4.);
                else p=ray.zx/m.y+sign(ray.y)*float2(1.,1.);
                p*=freq;
                float3 cell=float3(floor(p),freq);
                float seed=hash(cell);
                float2 off=frac(p)-.18-.64*float2(hash(cell+33.3),hash(cell+43.19));
                float r=length(off);
                float w=clamp(length(fwidth(p))*.51,.029,.238);
                float tint=hash(cell+31.01);
                float a=size*(.6+tint);
                return step(cutoff,seed)*(.191+.847*tint*tint)
                    *(1-smoothstep(a*.103,a+w,r))*min(1.,.139/w);
            }
            half4 frag(Varying i):SV_Target
            {
                float3 ray=normalize(i.ray);
                half3 base=lerp(_Night.rgb,_Dusk.rgb,exp2(-9.2*max(0,ray.y)));
                float dust=noise3(ray*5.71+8);
                base+=half3(.004,.016,.034)*dust*dust;
                base+=half3(.753,.863,1.05)*(stars(ray,156,.927,.044)*.791+stars(ray,81,.978,.062));
                float3 moon=normalize(_Planet.xyz);
                float3 forward=ray*dot(ray,moon)-moon;
                float radius=_Planet.w;
                float r=length(forward)/radius;
                float edge=clamp(1.33/(_ScreenParams.x*radius),.002,.056);
                if(dot(ray,moon)>.96 && r<1.36)
                {
                    float3 surface=normalize(forward/radius-sqrt(saturate(1-r*r))*ray);
                    float3 sun=normalize(float3(.386,.636,.87));
                    float albedo=noise3(surface*12.97)*.57+noise3(surface*48.3)*.32+noise3(surface*126.8)*.11;
                    float slope=saturate(dot(surface,sun)+(albedo-.5)*.09);
                    float glow=pow(saturate(dot(normalize(forward+.00001),sun)),2.7);
                    half3 night=half3(.017,.068,.138)*(.81+.357*albedo);
                    half3 rock=night+half3(1.034,1.064,1.176)*pow(slope,.792)*(.162+albedo*1.51);
                    rock+=half3(1.237,1.37,1.521)*glow*pow(saturate(r),31.);
                    float mask=1-smoothstep(1.032,1.163,r);
                    base+=half3(.121,.226,.378)*glow*exp2(-39*abs(r-1))*mask;
                    base=lerp(base,rock,(1-smoothstep(1-edge*.54,1+edge*.54,r))*mask);
                }
                return half4(base,1);
            }
            ENDCG
        }
    }
}

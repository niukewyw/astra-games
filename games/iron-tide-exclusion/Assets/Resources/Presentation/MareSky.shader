Shader "Iron Tide/Mare at aphelion"
{
    Properties
    {
        _Dawn("Dawn", Color) = (.74,.35,.20,1)
        _Twilight("Twilight", Color) = (.135,.24,.4,1)
        _Zenith("Vacuum", Color) = (.016,.025,.073,1)
        _Sun("Key direction", Vector) = (-.62,.38,.59,0)
        _Planet("Primary direction and radius", Vector) = (.36,.465,.87,.318)
        _Rime("Satellite direction and sine radius", Vector) = (-.056,.545,-.837,0)
        [NoScaleOffset] _RimeField("Slopes, albedo and basalt", 2D) = "gray" {}
    }
    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" }
        Cull Off ZWrite Off
        Pass
        {
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex skyVertex
            #pragma fragment skyFragment
            #include "UnityCG.cginc"
            struct Vertex { float4 clip:SV_POSITION; float3 direction:TEXCOORD0; };
            Vertex skyVertex(float4 pos:POSITION)
            {
                Vertex o;
                o.clip=UnityObjectToClipPos(pos);
                o.direction=pos.xyz;
                return o;
            }
            float4 _Sun, _Planet, _Rime;
            sampler2D _RimeField;
            half4 _Dawn,_Twilight,_Zenith;
            float hash3(float3 v)
            {
                v=frac(v*float3(.1031,.11369,.13787));
                v+=dot(v,v.yzx+19.19);
                return frac((v.x+v.y)*v.z);
            }
            float noise(float3 p)
            {
                float3 i=floor(p),f=frac(p);
                f=f*f*(3-2*f);
                return lerp(lerp(lerp(hash3(i),hash3(i+float3(1,0,0)),f.x),
                                lerp(hash3(i+float3(0,1,0)),hash3(i+float3(1,1,0)),f.x),f.y),
                            lerp(lerp(hash3(i+float3(0,0,1)),hash3(i+float3(1,0,1)),f.x),
                                lerp(hash3(i+float3(0,1,1)),hash3(i+1),f.x),f.y),f.z);
            }
            half stars(float3 dir,float scale)
            {
                float3 cell=dir*scale;
                float rnd=hash3(floor(cell));
                float3 centre=frac(cell)-.5;
                float a=saturate(1-dot(centre,centre)*37);
                return a*saturate((rnd-.943)*22)*saturate(1-length(fwidth(cell))*.94);
            }
            half3 gasGiant(float3 normal,float3 beam,float depth)
            {
                float3 axis=normalize(float3(-.29,.93,.18));
                float lat=dot(normal,axis);
                // Narrow wind belts break into vortices at the terminator.
                float3 p=normal*float3(3.2,5.1,3.2);
                float storm=noise(p)*.118+noise(p*2.6)*.049+noise(p*8)*.014;
                float band=lat+storm;
                float weather=noise(float3(3.5,band*19,1.9))*.52+
                      noise(float3(normal.x*2.1,band*61,normal.z*2.1))*.33+
                      noise(float3(normal.x*4,band*181,5.8))*.15;
                float high=smoothstep(.02,.073,abs(band-.18));
                half3 sulfur=lerp(half3(.91,.65,.43),half3(.82,.89,.91),high);
                half3 paint=lerp(half3(.12,.29,.48),sulfur,smoothstep(.18,.84,weather));
                float lambert=dot(normal,beam);
                float day=smoothstep(-.24,.63,lambert);
                float edge=pow(saturate(1-depth),3.1);
                half3 night=half3(.02,.044,.102)+half3(.042,.105,.17)*weather;
                half3 face=lerp(night,paint*(.56+.42*saturate(lambert)),day);
                return face+half3(.34,.72,1)*edge*(.19+.91*day);
            }
            // A fixed companion, seen from the opposite hemisphere to the primary.
            // The surface map carries no directional illumination. Derive the phase
            // from the same world-space sun that lights the ground and spacecraft.
            half3 satellite(half3 sky,float3 ray,float3 sun)
            {
                float3 pole=_Rime.xyz;
                float3 east=normalize(cross(float3(0,1,0),pole));
                float3 north=cross(pole,east);
                float2 disc=float2(dot(ray,east),dot(ray,north))/max(.001,_Rime.w);
                float radius=length(disc);
                float aa=max(.0012,fwidth(radius)*.6);
                float2 uv=.5+.479*disc;
                float2 dx=ddx(uv),dy=ddy(uv);
                half3 result=sky;
                [branch] if(_Rime.w>0 && dot(ray,pole)>0 && radius<=1+aa)
                {
                    half4 ground=tex2Dgrad(_RimeField,uv,dx,dy);
                    float face=sqrt(saturate(1-dot(disc,disc)));
                    float3 n=normalize(east*disc.x+north*disc.y-pole*face);
                    float3 rough=east*(ground.r-.5)+north*(ground.g-.5);
                    float3 local=normalize(n+1.36*(rough-dot(rough,n)*n));
                    half sunlight=saturate(dot(local,sun))*smoothstep(-.105,.135,dot(n,sun));
                    half3 rock=lerp(half3(.96,.923,.867),half3(.53,.679,.789),ground.a);
                    half3 light=rock*ground.b*(half3(.102,.137,.218)+
                        half3(1.08,.997,.876)*pow(sunlight,.62));
                    light+=half3(.029,.052,.091)*pow(saturate(1-face),2.3)*(.23+.77*sunlight);
                    result=lerp(light,sky,smoothstep(1-aa,1+aa,radius));
                }
                return result;
            }

            half4 skyFragment(Vertex input):SV_Target
            {
                float3 ray=normalize(input.direction),beam=normalize(_Sun.xyz);
                float height=max(0,ray.y);
                float alignment=saturate(dot(ray,beam));
                half3 horizon=lerp(_Twilight.rgb,_Dawn.rgb,pow(alignment,3.2));
                half3 colour=lerp(_Zenith.rgb,horizon,exp2(-height*6.4));
                float nebula=pow(saturate(1-abs(dot(ray,normalize(float3(.64,-.74,.16))))),8);
                colour+=half3(.14,.18,.31)*nebula*(.36*noise(ray*5)+.26*noise(ray*21));
                colour+=(stars(ray,119)*.92+stars(ray,241)*.57)*smoothstep(.03,.37,height);
                float3 centre=normalize(_Planet.xyz);
                float along=dot(ray,centre);
                float3 surfaceDelta=(ray*along-centre)/_Planet.w;
                float radius=length(surfaceDelta);
                float rim=max(.00055,fwidth(radius));
                float3 rings=normalize(float3(-.29,.93,.18));
                float denominator=dot(ray,rings);
                float reach=dot(centre,rings)/(abs(denominator)>.0001?denominator:.0001);
                float ringRadius=length(ray*reach-centre)/_Planet.w;
                float edge=max(.00075,fwidth(ringRadius));
                float trace=smoothstep(1.24-edge,1.34+edge,ringRadius)*(1-smoothstep(1.96-edge,2.14+edge,ringRadius));
                trace*=smoothstep(.014,.03+edge,abs(ringRadius-1.67));
                float veins=noise(float3(ringRadius*63,6.4,7));
                float banding=lerp(.36,.76,veins)+.1*sin(ringRadius*184)*saturate(1-edge*45);
                half3 ring=half3(.83,.63,.5)*banding;
                float ringAlpha=trace*step(0,reach)*.76;
                if(reach>along) colour=lerp(colour,ring,ringAlpha);
                if (along>0)
                {
                    float relief=sqrt(saturate(1-radius*radius));
                    float3 normal=normalize(surfaceDelta-ray*relief);
                    half3 giant=gasGiant(normal,beam,relief);
                    colour+=half3(.084,.32,.57)*exp2(-40*abs(radius-1));
                    colour=lerp(colour,giant,1-smoothstep(1-rim,1+rim,radius));
                }
                if(reach<=along) colour=lerp(colour,ring,ringAlpha);
                colour=satellite(colour,ray,beam);
                float separation=length(ray-beam);
                float glow=pow(alignment,16)*.26+pow(alignment,155)*.33+.018/(.018+separation);
                colour+=half3(1,.63,.34)*glow;
                colour=lerp(colour,half3(3,2.2,1.7),1-smoothstep(.018,.0205,separation));
                return half4(colour,1);
            }
            ENDCG
        }
    }
    FallBack Off
}

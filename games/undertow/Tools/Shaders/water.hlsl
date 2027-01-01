// Dielectric sky reflection, true mirrored depth reconciling with volume.
// Skin (xy ocean slope, z water thickness proxy, w entrained surface air).
const float dark=1.-saturate(Sector.x+Sector.y);
float deep=smoothstep(23500.,149000.,DepthM);
float2 slope=Skin.xy;
float crest=Skin.z;
float lace=Skin.w;
float3 normal=normalize(float3(-slope,1.));
float ndv=saturate(dot(normal,Eye));
float3 r=reflect(-Eye,normal);
float fres=.02037+.97963*pow(1.-ndv,5.);
float up=clamp(abs(r.z),0.,1.);
float2 uv=float2(.5+atan2(r.y,r.x)*.159154943,.502-asin(up)*(.305+.18*exp(-4.31*up)));
uv.x+=sin(Tide.x*.009)*.0135*smoothstep(.029,.17,up);
float3 env=Texture2DSampleLevel(Tex,TexSampler,uv,1.1+deep*1.7).rgb;
if(Sector.x>.5)env=float3(.119,.241,.368)+env*.951;
else if(Sector.y>.5)env=float3(.251,.194,.157)+env*float3(1.34,.92,.78);
else env*=float3(.78,.924,1.23);
float3 reflected=env;
if(Refraction.x>.5){
    float2 flat=float2(ViewPlane.x,1.-ViewPlane.y);
    float2 t=normalize(Eye.xy+.0001);
    float2 viewSlope=float2(dot(slope,float2(-t.y,t.x)),dot(slope,t));
    float2 xy=float2(.185,.378)*viewSlope;
    float2 guess=flat+xy*.54;
    float4 depthSample=Texture2DSampleLevel(SeaMirror,SeaMirrorSampler,saturate(guess),0);
    float leverage=saturate(1.-DepthM/max(1.,depthSample.a));
    float2 uv0=flat+xy*lerp(.073,.891,leverage);
    float2 uv1=flat+xy*lerp(.048,.768,leverage);
    float4 s0=Texture2DSampleLevel(SeaMirror,SeaMirrorSampler,saturate(uv0),0);
    float4 s1=Texture2DSampleLevel(SeaMirror,SeaMirrorSampler,saturate(uv1),0);
    float2 edge=min(uv0,1.-uv0);
    float w0=smoothstep(-79.,57.,s0.a-DepthM)*smoothstep(.001,.052,min(edge.x,edge.y));
    edge=min(uv1,1.-uv1);
    float w1=smoothstep(-79.,57.,s1.a-DepthM)*smoothstep(.001,.052,min(edge.x,edge.y));
    float3 seen=(min(3.7,s0.rgb)*w0+min(3.7,s1.rgb)*w1)/max(.0001,w0+w1);
    reflected=lerp(env,seen,saturate(w0+w1)*.948);
}
float3 sun=normalize(Sector.x>.5?float3(.53,-.84,.22):Sector.y>.5?float3(.952,.321,.148):float3(1.,0.,.071));
float glint=pow(saturate(dot(r,sun)),lerp(498.,151.,deep));
float3 light=float3(1.61,.971,.474)*glint*(1.37+.33*deep);
light+=float3(.27,.38,.51)*pow(saturate(dot(r,normalize(float3(-.29,-.51,.803)))),224.)*.43;
float3 forwardScatter=lerp(float3(.009,.042,.048),float3(.023,.094,.124),Sector.x);
float tau=saturate((crest-.52)*1.89)*(.24+.59*abs(dot(Eye.xy,sun.xy)));
// Both quay shelves and both gate foundations use OceanState::WaterDepth.
float bankY=abs(Coord0.y);
float2 rawDist=max(abs(float2(Coord0.x+253.,bankY-170.))-float2(24.85,26.2),0.);
float edgeD=min(215.36-bankY,length(rawDist));
float depth=lerp(10.3,116.,smoothstep(6.,84.,edgeD));
float shallow=1.-smoothstep(10.3,110.,depth);
float3 cast=float3(.0048,.013,.018)*dark+float3(.004,.013,.017)*Sector.x;
float3 ambient=(.284+.827*tau)*forwardScatter;
ambient+=(1.-crest*.29)*cast*(.83+.7*shallow);
ambient+=shallow*lerp(float3(.006,.01,.007),float3(.006,.021,.024),Sector.x);
float3 brightCloud=lerp(float3(.128,.166,.231),float3(.72,.752,.792),Sector.x);
brightCloud=lerp(brightCloud,float3(.564,.441,.338),Sector.y);
reflected+=brightCloud*(.074+.075*crest);
float3 foamTone=lerp(lerp(float3(.583,.671,.757),float3(.501,.492,.465),Sector.y),float3(.176,.233,.293),dark);
float3 emission=light+reflected*fres*(.947+.16*dark)+ambient*(1.-fres);
#ifdef UT_VOLUME
// Volume scattering, absorption, submerged geometry and direct specular
// are handled by UE's Single Layer Water pass, reduced beneath foam.
float3 haze=Sector.x>.5?float3(.38,.534,.641):Sector.y>.5?float3(.311,.225,.178):float3(.077,.12,.184);
return lerp(lerp(emission,foamTone*.581,lace),haze,.37*deep)*(1.+Tide.y*.97);
#else
float3 body=lerp(float3(.0039,.021,.035),float3(.011,.064,.079),crest);
if(Sector.x>.5)body=lerp(float3(.014,.091,.141),float3(.047,.207,.274),crest);
if(Sector.y>.5)body=lerp(float3(.012,.029,.038),float3(.018,.065,.082),crest);
float3 lit=emission+body*(1.-fres);
float3 fog=Sector.x>.5?float3(.38,.56,.69):Sector.y>.5?float3(.318,.209,.164):float3(.064,.089,.154);
return lerp(lerp(lit,foamTone,lace),fog,deep*.879)*(1.+Tide.y*1.317);
#endif

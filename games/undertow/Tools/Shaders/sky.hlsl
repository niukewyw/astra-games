float3 d=-Eye;
if(Tide.z<0) {
    float band=exp(-pow(abs(d.z+.027)*4.2,2.));
    return float3(.021,.020,.021)+float3(.058,.056,.055)*band;
}
// The wind transports two different cloud decks. No UV stretch at the horizon.
float sunward=pow(saturate(d.x),6.);
float altitude=asin(clamp(d.z,-1.,1.));
float h=max(d.z,0.);
float2 uv=float2(.5+atan2(d.y,d.x)*.159154943,.502-altitude*(.305+.18*exp(-4.31*h)));
float2 flow=Tide.x*float2(.00421,-.00281);
float2 a=d.xy/(.119+h)+flow;
float2 b=d.xy/(.071+h)+flow*2.31;
float base=gn.fbm(a*float2(1.78,1.19));
float2 swirl=float2(gn.fbm(a*6.3),gn.fbm(a*4.6+2.31));
float swell=gn.fbm(5.11*a+3.6*swirl);
float low=gn.fbm(4.1*b+2.37*base+1.5*swirl);
float detail=gn.fbm(a*31.+4.5*swirl);
float fringe=gn.fbm(a*float2(66.,53.)+detail*3.2);
float cloudCover=smoothstep(.029,.17,h);
// Distant cloud mass is stable in azimuth. Fine scud travels beneath it.
uv+=cloudCover*(swirl-.5)*float2(.0011,.00093)+float2(sin(Tide.x*.009)*.0135*cloudCover,0.);
uv.y=clamp(uv.y,.009,.508);
float3 cloud=Texture2DSampleLevel(Tex,TexSampler,uv,0).rgb;
float2 folds=float2(2.*uv.x-.6-.054*flow.x,.014+.88*uv.y+.0034*sin(.028*Tide.x));
float3 high=Texture2DSampleLevel(Tex,TexSampler,folds,.15).rgb;
float grain=.56+.63*swell+.36*detail+.26*(fringe-.5);
float grey=dot(cloud,float3(.26,.5,.24));
cloud=lerp(cloud,grey*float3(.58,.75,.97),.43);
float3 air=lerp(cloud,float3(.09,.142,.205)*(.62+base*1.09),.13+.15*low);
air=lerp(air,high*float3(.81,.96,1.),.147*cloudCover)*lerp(1.,grain,.67);
float underside=smoothstep(.36,.79,low*.58+base*.22+swell*.32);
air=lerp(air,air*.25+float3(.006,.018,.029),underside*.86);
float rain=smoothstep(.39,.82,gn.fbm(d.xy*13.42+flow*1.62+float2(0.,h*1.8)));
float strata=smoothstep(.144,.734,.41*low+.42*detail+.17*base);
float3 storm=air*float3(.685,.803,.92)*(.865+.27*strata);
storm=lerp(storm,cloud*float3(.405,.522,.68),smoothstep(.196,.581,h)*.272);
storm=lerp(storm,float3(.042,.073,.122),smoothstep(.841,1.,h));
float3 ground=lerp(float3(.056,.094,.161),float3(.226,.165,.161),sunward);
storm=lerp(ground,storm,smoothstep(-.064,.16,h));
storm=lerp(storm,float3(.081,.117,.177),rain*.33*(1.-smoothstep(.012,.27,h)));
float rim=pow(saturate(dot(d,normalize(float3(1.,0.,.051)))),235.);
storm+=float3(.711,.303,.154)*rim*saturate(.72-.55*low);
// Short dart leaders with a much broader light envelope in the cloud.
float2 g=float2(Tide.z>3 ? atan2(d.y,-d.x)-.851+d.z*.38 : atan2(d.y,d.x)+.27+d.z*.48,d.z);
float level=g.y;
float p=gn.n(float2(level*9.72,9.63))-.5;
float bend=.067*p+.021*(gn.n(float2(39.*level,61.))-.5)+.012*(gn.n(float2(117.*level,97.))-.5);
bend+=.0058*(gn.n(float2(287.*level,9.))-.5)+.0032*(gn.n(float2(736.*level,19.))-.5);
float path=g.x+bend;
float fork=path+(g.y-.213)*.55+.012*(gn.n(float2(g.y*74.,11.))-.5);
float haze=exp(-abs(path)*13.);
float bolt=smoothstep(.116,.208,g.y)*(1.-smoothstep(.39,.56,g.y));
float core=exp(-abs(path)*2641.)+.32*exp(-abs(fork)*2353.)*step(g.y,.213);
float patch=smoothstep(.362,.71,swell*.57+detail*.29+base*.37);
float flash=Tide.y;
float plume=gn.fbm(32.*g+swirl*2.)*haze;
storm+=float3(.55,.69,1.)*(flash*(.007+.87*plume)*cloudCover*patch+9.8*core*flash*flash*bolt*patch);
if (Sector.x > .5) {
    // Diffuse polar light. Blue shadow falls through the gaps in the spindrift.
    float3 zenith = lerp(float3(.421,.659,.835),float3(.049,.158,.29),smoothstep(.04,.57,h));
    float edge = pow(saturate(dot(d,normalize(float3(.53,-.84,.28)))),267.);
    float drift = saturate(.49*swell+.27*low+.17*base+.23*detail);
    float3 cirrus = float3(.78,.821,.899)*(.26+.72*grain)*(1.-.53*underside);
    float3 polar = lerp(zenith,cirrus,smoothstep(.33,.68,drift));
    polar += cloud*float3(.43,.53,.69);
    polar += (edge*3.4+pow(edge,.12)*.52)*float3(1.,.854,.706)*(1.-.77*underside);
    return lerp(float3(.48,.653,.747),polar,smoothstep(-.126,.208,h))*(1.+flash*.29);
}
if (Sector.y > .5) {
    // Mineral dust over a low sun. High air stays cooler than the ash horizon.
    float3 sunaxis=normalize(float3(.957,.324,.154));
    float glow=saturate(dot(d,sunaxis));
    float3 dust=lerp(float3(.084,.123,.189),float3(.43,.275,.171),1.-smoothstep(.013,.56,h));
    float3 ash=lerp(float3(.118,.116,.13),float3(.51,.414,.356),saturate(.39*low+.42*detail+.36*grain));
    float3 veil=lerp(dust,ash,saturate(underside*.93+cloudCover*.14));
    veil+=float3(1.,.66,.325)*pow(glow,27.)*(1.14-.7*low);
    veil+=float3(1.,.784,.429)*pow(glow,1098.)*(2.15-1.22*low);
    veil+=float3(4.2,3.6,1.97)*smoothstep(.99955,.99981,glow);
    veil=lerp(veil,storm*float3(1.42,1.,.85),.29+.21*cloudCover);
    return lerp(float3(.34,.248,.202),veil,smoothstep(-.09,.118,h))*(1.+flash*.46);
}
return storm*(.81+flash*.433);

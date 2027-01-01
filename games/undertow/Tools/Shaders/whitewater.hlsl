// Directional short wind seas are below the physical water mesh's
// resolution. Filter by screen footprint before adding their surface slope.
float footprint=max(.003,max(length(ddx(sea)),length(ddy(sea))));
float distant=smoothstep(.06,2.71,footprint);
float2 w=sea+float2(1.01,.38)*tm;
float2 turning=float2(gn.n(w*.187),gn.n(w*.13+21.71))-.5;
float2 q=sea+.92*deriv+turning*.963+orbital*float2(.178,.11);
float2 drift=q+float2(1.354,.394)*tm;
float2 chord=mul(float2x2(.923,.386,-.386,.923),drift);
float2 crossing=mul(float2x2(.88,-.475,.475,.88),q+float2(1.61,-.73)*tm);
float2 micro=float2(0,0);
float4 phase=q.x*float4(1.13,1.31,2.71,3.09)+q.y*float4(-.41,.878,-1.25,1.807)+tm*float4(3.435,3.94,5.413,5.94);
float4 chop=cos(phase+.989*turning.x+1.66*turning.y);
micro+=float2(dot(chop,float4(.053,.041,.032,.024)),dot(chop,float4(-.021,.027,-.016,.015)))*(1.-smoothstep(.23,1.66,footprint));
float4 phase2=q.x*float4(3.76,5.71,8.26,11.32)+q.y*float4(2.299,-1.33,3.79,-6.239)+tm*float4(6.574,7.58,9.44,11.26);
chop=cos(phase2+chop*.83+3.314*turning.y);
micro+=float2(dot(chop,float4(.027,.023,.022,.021)),dot(chop,float4(.016,-.008,.023,-.019)))*(1.-smoothstep(.106,.509,footprint));
float mip=1.-smoothstep(.038,.47,footprint);
float2 windlets=float2(gn.n(chord*float2(6.36,1.81)+turning*.631),gn.n(crossing*float2(3.21,8.78)))-.5;
float agitation=.84+gn.n(chord*.08)*.29+.59*entrained;
float2 gradient=(deriv+agitation*(micro+windlets*.184*mip)*Tide.z)*(1.-.54*distant);

// Near-overlap of the wave orbits forms a crest. Resolve the largest
// compression of the horizontal displacement, not just the total height.
// Combine fresh and lingering air by age on the moving wave; vessels and
// impacts have a separate, simulated history advected in the basin grid.
float4 isotropic=squeezeX+squeezeY;
float4 shear=squeezeX-squeezeY;
float4 collapse=.5*(isotropic+sqrt(max(0.,shear*shear+4.*squeezeZ*squeezeZ)));
float4 breaking=smoothstep(.141,.301,collapse)*(.16+.84*smoothstep(-.73,1.37,historyH));
float young=breaking.x;
float previous=max(.89*breaking.y,max(.476*breaking.z,.227*breaking.w));
float gust=gn.fbm(chord*float2(.109,.051)+turning*.61);
float ridge=gn.fbm(chord*float2(.541,.146)+.45*turning);
float tendril=gn.fbm(crossing*float2(.696,.39)+turning*.88+gradient*.481);
float height01=saturate(.52+elev*.278);
float depthEdge=1.-smoothstep(.012,2.49,max(0.,Bottom));
float crest=saturate(max(young,previous)*(.19+1.32*gust+.37*ridge));
float churn=entrained*(.493+.66*tendril+.19*ridge);
// Local slab depth and windward walls. The quay is interrupted by
// buttresses, so the backwash follows the waterline rather than a band.
float2 gateDistance=max(abs(float2(sea.x+253.,abs(sea.y)-170.))-float2(24.85,26.2),0.);
float rimD=min(215.36-abs(sea.y),length(gateDistance));
float shoreline=saturate(1.-smoothstep(.07,6.11,rimD+.72-1.46*ridge));
float wall=shoreline*(1.-smoothstep(429.,477.,abs(sea.x)));
float bank=wall*(.26+.83*height01)*smoothstep(.18,.74,.48*gust+.52*ridge);
float flood=max(max(crest,bank),churn);
float supply=saturate(flood+depthEdge*(.077+.39*entrained)*(.45+1.16*tendril));
float2 fold=sea+float2(.854,.277)*tm+turning*.98+deriv*1.92;
float2 fold2=mul(float2x2(.932,.361,-.361,.932),fold);
float2 foamUV=fold2*float2(.71,.48)+float2(ridge,tendril)*1.07+turning*.923;
float roll=gn.fbm(foamUV*float2(1.36,.96)+.68*turning);
float pores=gn.n(fold2*float2(8.4,6.61)+turning*3.9+roll)*.17;
float2 plumes=fold2*float2(.0321,.0397)+.033*float2(ridge,tendril)+.018*gradient;
float2 skim=mul(float2x2(.748,.664,-.664,.748),fold2)*float2(.0807,.0921);
skim+=float2(.351,.412)+.037*float2(roll,ridge)+float2(.013,-.009)*tm;
float2 cusp=frac(plumes);
float2 low=min(cusp,1.-cusp);
float span=smoothstep(.002,.059,min(low.x,low.y));
float key=Texture2DSample(Froth,FrothSampler,plumes).r;
float detail=Texture2DSample(Froth,FrothSampler,skim).r;
float air=lerp(detail,key,span);
float threads=pow(max(.00001,air),.591);
float whorl=pow(max(.00001,detail),.53);
float fresh=saturate(.94*young+.63*entrained+depthEdge*.19);
float breakup=.69*threads+.4*whorl+.32*(roll-.416)+.31*(ridge-.54);
float lace=smoothstep(.325,.864,.67*supply+.72*breakup+pores-.167);
float froth=(.71*lace+.75*threads+.39*whorl)*smoothstep(.043,.514,supply);
float wetFilm=.033*supply+.192*saturate(entrained)*(.32+.96*tendril);
float distantFoam=.275*supply+.257*pow(supply,2.15);
float opacity=lerp(froth+wetFilm,distantFoam,smoothstep(.174,1.83,footprint));
opacity=saturate(opacity+.15*fresh*lace);
float microMask=1.-smoothstep(.137,.89,footprint);
gradient=lerp(gradient,.75*gradient+microMask*.114*float2(roll-.5,whorl-.22),opacity);
return float4(gradient,saturate(height01+.28*convergence),opacity);

// Metric projections on the cliff mesh. A different register on each
// face and two independent scales keep the bedding continuous on corners.
float tag=Coord1.y;
bool iceFace=abs(tag-8.)<.3&&Sector.x>.5&&Coord0.x<.052;
if(!iceFace&&(tag<10.5||tag>11.5))return float4(1,0,0,0);
float3 p=float3(Coord2,Coord3.x);
float3 n=normalize(Geometric);
float3 weight=pow(abs(n),float3(4.,4.,4.));
weight/=max(.00001,weight.x+weight.y+weight.z);
if(iceFace){
    // Both projections are constructed from the undeformed mesh so small
    // floating fragments carry their own ice rather than swimming through it.
    float bend=gn.noise(p*float3(.021,.032,.072)+float3(0.,.42,2.73));
    float3 vp=p+float3(5.1,3.2,-3.7)*(bend-.5);
    float3 u=vp/float3(37.91,32.61,-30.64);
    float3 v=(vp.yxz+float3(-4.5,2.2,3.4))/float3(-12.68,14.72,-12.19);
    v.z+=.212*v.y-.158*v.x;
    float3 cutA=float3(Texture2DSample(Firn,FirnSampler,u.yz).g,
                       Texture2DSample(Firn,FirnSampler,u.xz+.411).g,
                       Texture2DSample(Firn,FirnSampler,u.xy+.213).g);
    float3 cutB=float3(Texture2DSample(Firn,FirnSampler,v.xz).g,
                       Texture2DSample(Firn,FirnSampler,v.yz+.128).g,
                       Texture2DSample(Firn,FirnSampler,v.xy+.632).g);
    float3 edge=min(frac(u),1.-frac(u));
    float3 ramp=smoothstep(.005,.071,min(edge.yxx,edge.zzy));
    float a=dot(lerp(cutB,cutA,ramp),weight),b=dot(cutB,weight);
    float cleft=clamp(1.97*a+1.1*b,.07,2.29);
    float snowCap=smoothstep(.46,.93,n.z+.44*(a-.31)+.27*(bend-.5))*smoothstep(1.2,5.6,p.z);
    float3 dsIce=ddx(p),dtIce=ddy(p);
    float3 uIce=cross(dtIce,n),vIce=cross(n,dsIce);
    float detIce=dot(dsIce,uIce);
    float planar=(.311*a+.126*b+.063*bend)*lerp(1.,.47,snowCap);
    float3 slopeIce=(uIce*ddx(planar)+vIce*ddy(planar))*sign(detIce)/max(1.e-7,abs(detIce));
    float3 east=normalize(cross(abs(n.z)>.92?float3(0,1,0):float3(0,0,1),n));
    float2 roughIce=-float2(dot(slopeIce,east),dot(slopeIce,cross(n,east)));
    return float4(cleft,snowCap,clamp(roughIce,-.67,.67));
}
float belt=gn.fbm(p.xy*.00341+float2(.00077,-.00161)*p.z);
float fault=gn.noise((p+float3(41.,0.,75.))*float3(.011,.012,.024));
float uplift=gn.fbm(p.xy*.018+float2(.0112,.0033)*p.z);
float3 displaced=p+float3(18.12*(belt-.5),15.*(belt-.5),29.2*belt+2.53*fault-.109*p.x+.041*p.y);
float3 coarse=displaced/float3(142.8,152.7,-116.9);
float3 fine=(displaced.yxz+float3(4.1,-17.91,28.17))/float3(43.1,51.,-48.);
fine.z+=.153*fine.y-.114*fine.x;
float3 grainA=float3(Texture2DSample(Schist,SchistSampler,coarse.yz).g,
                     Texture2DSample(Schist,SchistSampler,coarse.xz+.328).g,
                     Texture2DSample(Schist,SchistSampler,coarse.xy+.612).g);
float3 grainB=float3(Texture2DSample(Schist,SchistSampler,fine.xz+.61).g,
                     Texture2DSample(Schist,SchistSampler,fine.yz+.13).g,
                     Texture2DSample(Schist,SchistSampler,fine.xy+.27).g);
float3 boundary=min(frac(coarse),1.-frac(coarse));
float3 fade=smoothstep(.002,.082,min(boundary.yxx,boundary.zzy));
float mixA=dot(lerp(grainB,grainA,fade),weight);
float mixB=dot(grainB,weight);
float bedding=clamp((mixA*3.93+mixB*2.31),.084,2.47);
float scree=gn.noise(p*float3(.113,.151,.281));
float slab=gn.noise(p*float3(.016,.019,.117)+belt*.78+float3(0.,0.,.012*p.x));
float shade=lerp(.41,1.56,smoothstep(.17,.846,slab*.68+fault*.32));
float rock=shade*(.76+uplift*.49)*lerp(.097,1.14,bedding);
// Snow finds sloping shelves and filled cracks in the ice sector only.
// Keep steep fracture planes bare, even at the top of a ridge.
float high=smoothstep(47.,348.,p.z+102.*(belt-.5));
float drift=.48*(scree-.5)+.41*(uplift-.5)+.31*(fault-.5);
float slope=n.z-.14+.246*high+drift+.163*clamp(1.-bedding,-1.,1.);
float snow=smoothstep(.606,.842,slope)*smoothstep(80.,253.,p.z+51.*(fault-.5))*Sector.x;
float3 ds=ddx(p),dt=ddy(p);
float3 r0=cross(dt,n),r1=cross(n,ds);
float determinant=dot(ds,r0);
float relief=(.38*mixA+.115*mixB+.035*slab)*lerp(1.,.41,snow);
float3 gradient=(r0*ddx(relief)+r1*ddy(relief))*sign(determinant)/max(1.e-7,abs(determinant));
float3 tangent=normalize(cross(abs(n.z)>.92?float3(0,1,0):float3(0,0,1),n));
float2 rough=-float2(dot(gradient,tangent),dot(gradient,cross(n,tangent)));
return float4(rock,snow,clamp(rough,-.427,.427));

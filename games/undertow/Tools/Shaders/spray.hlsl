// One translucent material, with the geometric contour carried by actual
// strips. Modes are constant across every triangle. Sheet coordinates advect
// with the crest instead of stepping through a camera-facing flipbook.
float2 uv=Coord0;
float2 p=uv*2.-1.;
float seed=Coord1.x;
float kind=Coord1.y;
float age=saturate(Coord2.x);
float a=Occl*SoftIntersection;
[branch] if(kind>6.5){
    // Tapering drainage sheets advect with their recorded release positions.
    float breakup=gn.n(float2(8.7*uv.x+seed,2.63*uv.y+seed*.47));
    float fibers=gn.n(float2(16.1*uv.x+breakup,uv.y*.94+seed));
    float fill=smoothstep(.12+.47*age,.59+.17*age,.47*breakup+.53*fibers);
    float soft=1.-smoothstep(.49,1.,abs(p.x));
    return a*saturate(.22+.88*fill)*soft*(1.-.44*age);
}
[branch] if(kind>5.5){
    float q=1.-saturate(p.x*p.x);
    return a*q*q*(1.-smoothstep(.28,1.,abs(p.y)))*(.52+.48*uv.y);
}
[branch] if(kind>4.5){
    float f=gn.n(float2(uv.x*1.17,seed+age));
    float x=p.y+(f-.5)*age*.82;
    return a*saturate(1.-x*x*1.3)*lerp(.39,1.,f);
}
[branch] if(kind>3.5){
    float v=gn.n(float2(uv.x*16.+age*.15,seed+uv.y*.29));
    return a*smoothstep(0.,.52,uv.x)*(1.-smoothstep(.94,1.,uv.x))*smoothstep(.32,.81,v);
}
[branch] if(kind>2.5){
    // The crests decay into longitudinal rafts of bubbles. Thicker upstream
    // lips and thinner, reticulated tails have separate coverage.
    float2 flow=float2(uv.x*2.34,uv.y*3.75)+float2(seed,age*.81);
    float broad=gn.n(flow);
    float fine=gn.n(flow*3.29+float2(3.81,broad+age));
    float bubble=gn.n(flow*8.17+fine);
    float lace=.51*broad+.34*fine+.15*bubble;
    float y=p.y+(fine-.5)*.51;
    float cover=1.-smoothstep(.17,1.,abs(y));
    return a*cover*smoothstep(.21,.69,lace+.16*cover-.21*age);
}
[branch] if(kind>1.5){
    // A thin, backlit film. Reflected light must not imply solid mass:
    // narrow longitudinal gaps form first, then grow through the curled lip.
    // Use physical arc length along X, blend between the rooted and rolling
    // flow on Y. Higher frequencies are confined to the air-water boundary.
    float2 advect=float2(uv.x+seed*.75,uv.y-age*(.38+.21*uv.y)+seed*.491);
    float strand=gn.n(advect*float2(3.87,1.62));
    float bow=gn.n(advect*float2(1.45,3.76)+strand*.52);
    float veil=gn.n(advect*float2(9.13,6.56)+float2(bow,strand)*1.43);
    float fleck=gn.n(advect*float2(23.1,14.5)+veil*1.76);
    float foam=.27*strand+.23*bow+.31*veil+.19*fleck;
    float turn=smoothstep(.27,.77,uv.y);
    float rip=smoothstep(.13,.89,age);
    float threshold=.316+.18*turn+.187*rip;
    float roots=smoothstep(threshold-.105,threshold+.104,foam);
    float beads=smoothstep(.46,.73,.51*veil+.49*fleck+.053*strand);
    float holes=smoothstep(.18,.57,.56*veil+.44*strand-.11*rip);
    float base=(1.-smoothstep(.19,.56,uv.y))*.08*(1.-rip);
    float diffuse=roots*(.52+.28*veil)*(1.-.54*turn);
    float edge=turn*beads*(.31+.48*roots)*(1.-.61*rip);
    return a*(base+(diffuse+edge)*holes)*(1.-smoothstep(.827,.983,uv.y));
}
[branch] if(kind>.5){
    float tip=1.-smoothstep(.43,1.,abs(p.y));
    float r=p.x*(1.25-.29*p.y);
    return a*tip*saturate(1.-r*r);
}
float2 st=p*2.32+float2(seed+age*.34,seed*.39-age*.91);
float cloud=gn.fbm(st+gn.n(st*1.61+seed)*.36);
float body=saturate(1.12-dot(p,p)*1.2+(cloud-.52)*1.62);
return a*body*body*saturate(cloud*1.81-.19);

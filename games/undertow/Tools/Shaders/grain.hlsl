float3 p=float3(Coord2,Coord3.x);
float wet=gn.noise(p*float3(5.,5.,.83));
float r=Coord0.y+.103*(gn.noise(p*9.4)-.5)+.114*(wet-.53);
r-=.066*Coord3.y;
if(Coord1.y>10.5 && Coord1.y<13.5)r=max(.735,r);
if(Coord1.y>30.5)return .987;
if(Coord1.y>13.5)r=lerp(.19,.71,smoothstep(1.3,6.,p.z+wet));
if(Coord1.y<1.5)r-=.066+.072*smoothstep(.51,.74,wet);
if (Shipyard.x>.5 && Coord1.y<1.5) {
    float3 q=p;
    q.xy=mul(float2x2(.557,-.831,.831,.557),q.xy);
    float relief=1.-smoothstep(.036,.224,length(fwidth(p)));
    float roll=gn.noise(float3(q.xy*1.91,q.z*14.34)+Wear.x*.53);
    float brushed=.148*(roll-.5)*relief;
    float burnished=smoothstep(.81,.94,Coord0.x)*(1.-smoothstep(.17,.36,Coord0.y));
    r=Coord0.y+brushed+.24*(Wear.x-.465)+.1*Wear.y-.068*Coord3.y;
    r+=.071*smoothstep(.02,.63,Wear.z)-.136*smoothstep(.67,.97,Wear.z);
    r=lerp(r,Coord0.y*.88+brushed*.5,burnished);
    if(Tide.z>=0.)r-=.046+.047*smoothstep(.48,.736,wet);
}
if(Shipyard.z>.5 && Coord1.y>3.5){
    float horn=smoothstep(5.4,5.98,Coord1.y);
    float enamel=1.-smoothstep(4.13,4.75,Coord1.y);
    r=Coord0.y+.052+.14*(Wear.x-.5)+.11*(Wear.y-.5)+.076*Wear.z;
    r+=horn*.027-enamel*.041-.066*Coord3.y;
    if(Tide.z>=0.)r-=.035;
}
r=lerp(r,clamp(r*.58,.141,.375),.818*DampFilm.x);
r=lerp(r,.474,.83*DampFilm.y);
if(Coord1.y==3)r=Coord0.y;
return lerp(clamp(r,.085,.83),.49,TideA);

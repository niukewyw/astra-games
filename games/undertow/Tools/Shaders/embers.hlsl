float2 p=Coord0*2.-1.;
float off=saturate(1.-p.x*p.x);
float coverage=Occl*saturate(SoftIntersection*3.);
if(Coord1.y>1.5)return coverage*off*(1.-smoothstep(.8,1.,abs(p.y)));
if(Coord1.y>.5){
    float tail=smoothstep(.0,.81,Coord0.y);
    float nose=1.-smoothstep(.81,1.,Coord0.y);
    return coverage*off*off*tail*nose;
}
float r=dot(p,p);
return coverage*exp2(-4.2*r)*saturate(1.-r);

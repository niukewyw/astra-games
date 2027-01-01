float3 p=float3(Coord2,Coord3.x);
float kind=Coord1.y;
if(kind>30.5)return float3(0.,0.,1.);
if((kind>10.5 && kind<11.5)||(abs(kind-8.)<.3&&Coord0.x<.052))return normalize(float3(Strata.zw*(1.-TideA),1.));
float grit=gn.noise(p*15.43)*.46+gn.noise(p*4.11)*.54;
float strength = kind==3 || kind==8 ? 0 : (kind>3.5 ? .4:.105);
float2 n=float2(grit-.5,gn.noise(p*10.7+3.17)-.5);
if (Shipyard.x>.5 && kind<1.5){
    float fine=1.-smoothstep(.028,.148,length(fwidth(p)));
    float3 t=p;
    t.xy=mul(float2x2(.613,-.79,.79,.613),t.xy);
    t.xz=mul(float2x2(.969,.247,-.247,.969),t.xz);
    float sweep=gn.noise(t*float3(1.28,1.53,21.11));
    n.x=gn.noise(t*float3(8.26,6.97,1.36)+.331)-.5;
    n.y=.51*(sweep-.5)+.47*(gn.noise(t.yzx*4.85+1.63)-.5);
    float pits=smoothstep(.28,.68,Wear.z);
    strength=lerp(.022,.116+.093*pits,fine);
}
if(Shipyard.z>.5 && kind>3.5){
    float fine=1.-smoothstep(.051,.27,length(fwidth(p)));
    float horn=smoothstep(5.4,5.95,kind);
    strength=.04+fine*lerp(.221,.306,horn);
    n.x+=.36*(Wear.y-.48);
    n.y+=.31*(Wear.z-.19);
}
return normalize(float3(n*strength*(1-TideA),1));

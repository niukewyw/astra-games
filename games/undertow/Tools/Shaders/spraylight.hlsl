float kind=Coord1.y;
float3 rgb=Tint.rgb*Tint.rgb;
// Per-region water and sky illumination arrive in vertex tint.
float3 storm=float3(.93,.969,1.);
float rim=pow(saturate(dot(Eye,float3(.66,-.73,-.173))),6.);
float3 scatter=float3(1.,.73,.49)*rim*.57;
float3 light=storm+scatter;
if(kind<.5){
    float shade=smoothstep(.03,.98,Coord0.y);
    light*=.76+.29*shade;
}else if(kind>1.5 && kind<2.5){
    float whitewater=smoothstep(.31,.71,Coord0.y);
    float underside=smoothstep(.81,1.,Coord0.y);
    float3 body=lerp(float3(.77,.82,.85),float3(1.02,1.03,1.017),whitewater);
    light*=body*(1.-.34*underside)*Coord2.y;
    light+=float3(.18,.146,.092)*rim*whitewater*(1.-.58*Coord2.x);
}else if(kind>.5 && kind<1.5){
    // Narrow glints on individual fast droplets.
    light*=.89+.55*rim+.27*smoothstep(.49,.86,Coord0.y);
}else if(kind>2.5 && kind<3.5){
    light*=float3(1.08,1.06,1.02);
}else if(kind>6.5){
    float sheen=.87+.17*saturate(1.-abs(Coord0.x*2.-1.));
    light*=sheen*Coord2.y;
}else if(kind>5.5){
    light*=.87;
}
return rgb*light*(1.+Tide.y*1.39);

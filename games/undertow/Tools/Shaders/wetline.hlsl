// Dynamic water film. XYZ are wet coverage, ragged contact foam, later
// drainage glint. Shore props and dry dock avoid all water texture reads.
float3 P=AbsoluteP*.01;
float2 Coord0=P.xy;
float margin=clamp(length(fwidth(P)),.047,.61);
[branch] if (Wash.x<.5||Tide.z<0.)return float3(0.,0.,0.);
float retention=Wash.y;
[branch] if(P.z>13.&&retention<.018)return float3(0.,0.,0.);
float reach=0.;
float depth=20.;
float exposed=0.;
[branch] if(P.z<14.){
    //WATER_ELEVATION
    depth=P.z-elev;
    exposed=humidity;
    reach=1.-smoothstep(0.,Wash.z>2.5?4.91:8.31,depth);
}
float3 R=float3(Coord2,Coord3.x);
float drip=gn.noise(R*float3(3.71,3.71,.26)+float3(0.,0.,1.19*Tide.x));
float spray=gn.noise(R*float3(1.82,2.71,.84)+2.13*drip);
float flux=.29+.37*drip+.72*spray;
float carried=retention*flux;
float drain=lerp(reach*flux,1.,1.-smoothstep(-.27,1.1+margin,depth));
float wet=saturate(max(carried,drain));
float wateredge=1.-smoothstep(.03,.61+margin,abs(depth+.11-.33*(drip-.5)));
float ragged=wateredge*saturate((exposed+.14)*(.21+1.51*spray));
float drop=smoothstep(.501,.828,drip*.72+spray*.28)*wet*(1.-smoothstep(.31,1.12,margin));
return float3(wet,ragged,drop);

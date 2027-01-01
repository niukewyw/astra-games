// A broad photographic sweep. The occlusion kernels follow the feet, tail
// and toe supports in world space. Direct shadows still come from the key.
float2 p=Coord2;
float3 pads[8]={Seat0,Seat1,Seat2,Seat3,Seat4,Seat5,Seat6,Seat7};
float shadow=1.;
[unroll]for(int i=0;i<8;++i){
    float3 pad=pads[i];
    float2 uv=(p-pad.xy)/max(.01,pad.z);
    uv.x*=.864;
    float d=dot(uv,uv);
    float near=exp2(-1.8*d);
    float spread=exp2(-.357*d);
    shadow*=1.-saturate(pad.z)*(.69*near+.23*spread);
}
float2 base=p/float2(44,38);
float radial=dot(base,base);
float pool=exp2(-radial*1.27);
float tape=1.-smoothstep(88.,295.,length(p));
float close=1.-smoothstep(.045,.275,length(fwidth(p)));
float stone=gn.fbm(p*.82+gn.n(p*.13)*.23)-.5;
float tooth=(gn.n(p*8.35)-.5)*close;
float shade=(1.-.51*pool)*shadow*(1.+.087*stone+.081*tooth);
float fall=1.-smoothstep(132.,483.,length(p));
float band=exp(-pow(abs(.027-Eye.z)*4.2,2.));
float3 horizon=float3(.021,.020,.021)+float3(.058,.056,.055)*band;
float fill=lerp(.075,.094,tape)+.007*exp2(-dot((p-36.)*.019,(p-36.)*.019));
return float4(lerp(horizon,float3(1.,.99,1.014)*fill*shade*.71,fall),shade*tape);

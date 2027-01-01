// R is salt bloom and oiling. G is run-off. B is chipped lacquer.
// The channels are shared by the colour, roughness and lighting paths.

float3 p=float3(Coord2,Coord3.x);
float pix=length(fwidth(p));
float resolve=1.-smoothstep(.055,.28,pix);
float detail=1.-smoothstep(.016,.087,pix);
// Organic surfaces reuse these three fields for pigment, growth rings,
// and the grazing cracks of the keratin layer, always in local space.
[branch] if(Shipyard.z>.5 && Coord1.y>3.5 && TideA<.5){
    float3 u=p.yzx;
    u.xy=mul(float2x2(.622,-.783,.783,.622),u.xy);
    u.yz=mul(float2x2(.946,-.324,.324,.946),u.yz);
    float stain=.65*gn.noise(u*.42)+.35*gn.noise(u.zxy*1.34);
    float crease=gn.noise(p*float3(.87,2.77,1.34)+stain*.92);
    float fleck=gn.noise(u*float3(3.13,3.21,6.67)+crease);
    float rim=1.-smoothstep(.02,.092,abs(crease-.47+.088*(fleck-.5)));
    float patch=lerp(.5,.63*fleck+.37*gn.noise(u.yzx*13.89),resolve);
    return float3(stain,lerp(.5,crease,resolve),rim*resolve*.57+patch*.43);
}
[branch] if(Shipyard.x<.5||Coord1.y>=1.5||TideA>.5)return float3(.5,0.,0.);
// Rotate scales independently. Sampling a common axis-aligned lattice
// for paint, gloss and height produces square spots on the back plating.
float3 q=p+float3(5.34,-9.76,3.68);
q.xy=mul(float2x2(.81649,-.57736,.57736,.81649),q.xy);
float3 t=q;
t.yz=mul(float2x2(.811,-.585,.585,.811),q.yz);
float film=gn.noise(t*.53)*.47+gn.noise(t.yzx*1.46)*.34+gn.noise(t.zxy*3.82)*.19;
float swirl=gn.noise(q.zxy*1.14);
float3 striation=q*float3(7.23,6.78,.49);
float stain=gn.noise(striation+float3(.31,.29,.22)*swirl);
float streak=gn.noise(striation.yxz*float3(.413,.449,.6)+film*.69);
float furrow=lerp(.5,gn.noise(float3(q.x*27.8,q.y*26.5,q.z*1.18)+stain*.64),detail);
float bleed=smoothstep(.585,.79,.55*streak+.25*stain+.2*furrow);
float run=bleed*lerp(.55,1.,resolve)*(.69+.31*swirl);
float3 v=t.zxy;
v.xz=mul(float2x2(.553,.833,-.833,.553),v.xz);
float pits=lerp(.5,gn.noise(v*7.1+film*1.61),resolve);
float speck=lerp(.5,gn.noise(v.yzx*23.43+stain),detail);
float shoulder=smoothstep(.41,.97,Coord3.y);
float crevice=saturate(1.04-1.41*Occl);
float primer=saturate(.71*shoulder+.49*crevice);
float metal=smoothstep(.83,.921,Coord0.x)*(1.-smoothstep(.17,.34,Coord0.y));
float chip=smoothstep(.711,.818,.45*pits+.19*speck+.18*film+.25*primer+.075*bleed);
float salt=gn.noise(float3(q.xy*13.64,q.z*2.4)+1.3*stain);
float stripe=smoothstep(.69,.862,.48*salt+.33*streak+.19*stain);
chip=max(chip,stripe*(.38+.54*primer)*resolve);
chip*=1.-.86*metal;
return float3(film,run+.26*stripe*resolve,chip);

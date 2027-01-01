float3 c=pow(max(Tint.rgb,.0001),2.2);
float3 n=normalize(Nrm);
float3 r=reflect(-Eye,n);
float f=pow(1.-saturate(dot(n,Eye)),3.7);
float m=Coord1.y;
float metal=lerp(Coord0.x,.13,TideA);
float ao=saturate(Occl*1.07);
float hemi=saturate(.52+.44*n.z+.15*n.y);
float3 fill=lerp(float3(.063,.086,.12), float3(.44,.56,.75),hemi);
float3 reflected=lerp(float3(.015,.025,.056),float3(.22,.34,.56),smoothstep(-.13,.55,r.z));
reflected+=float3(1.,.59,.37)*smoothstep(.76,.99,dot(r,normalize(float3(1.,0.,.15))))*1.27;
reflected+=float3(.43,.57,.86)*smoothstep(.85,1.,dot(r,normalize(float3(-.23,-.98,.48))));
// The plinth is lit with broad rectangular photographic sources. Mask them
// using the actual reflection direction and widen each edge with roughness.
if (Tide.z < 0.) {
    float haze = .016+.56*Coord0.y*Coord0.y;
    float key = dot(r,normalize(float3(.82,.36,.67)));
    float strip = dot(r,normalize(float3(-.38,-.94,.07)));
    float top = smoothstep(.77-2.*haze,.89+haze,r.z);
    float keybox = smoothstep(.801-haze,.91+haze,key)
        * (1.-smoothstep(.42-haze,.45+haze,abs(r.z-.51)));
    float edgebox = smoothstep(.80-haze,.96+haze,strip)
        * (1.-smoothstep(.146-haze,.18+haze,abs(r.x+.34)));
    float face = smoothstep(.975-haze,1.,dot(r,normalize(float3(-.88,.24,.29))));
    reflected = lerp(float3(.085,.084,.083),float3(.25,.245,.25),smoothstep(-.27,.02,r.z));
    reflected += float3(1.14,1.093,1.04)*keybox+float3(.75,.81,.94)*edgebox;
    reflected += float3(.71,.68,.67)*top+float3(1.23,1.135,.995)*face;
    reflected *= .92+.075*Coord3.y;
    fill = lerp(float3(.17,.165,.158),float3(.77,.769,.786),hemi);
    c=lerp(c,float3(.48,.472,.457),TideA);
    if(m>30.5){
        float2 groundXY=Coord2/float2(50,41);
        float contact=exp2(-dot(groundXY,groundXY)*1.95);
        float falloff=smoothstep(81.,196.,length(Coord2));
        return lerp(float3(.047,.046,.047)*(1.-contact*.84),float3(.078,.075,.075),falloff);
    }
}else if(Sector.x>.5) {
    reflected *= float3(1.5,1.6,1.56);
    reflected += float3(.096,.195,.23)*smoothstep(-.3,.31,r.z);
    fill=lerp(float3(.135,.223,.25),float3(.62,.81,.95),hemi);
}else if(Sector.y>.5) {
    reflected=reflected*float3(1.28,.94,.69)+float3(.25,.146,.069)*smoothstep(-.15,.98,1.-abs(r.z));
    fill=lerp(float3(.106,.083,.092),float3(.73,.64,.537),hemi);
}
float3 ambient=c*fill*(.53-.23*metal);
float3 coat=reflected*(f*.43+.028+metal*(.04+.58*c))*(1.-.57*Coord0.y);
float3 col=(ambient+coat)*(ao*.83+.17)*(1.+Tide.y*1.32);
if (Shipyard.x>.5 && m<1.5 && TideA<.5){
    float burnished=smoothstep(.81,.94,Coord0.x)*(1.-smoothstep(.17,.36,Coord0.y));
    float bloom=smoothstep(.5,.736,Wear.x);
    float patina=Wear.y*.28+.22*bloom+.18*Wear.z;
    float glaze=lerp(.081,.158,burnished)+.055*smoothstep(.65,.91,Wear.z);
    col*=lerp(1.039-patina,1.163,burnished);
    col+=reflected*ao*glaze*(.21+.59*metal)*(.47+.49*Coord3.y)*(.48+.73*Wear.x);
    col+=c*fill*(Shipyard.y==1.?.134:.072)*ao;
    float scab=smoothstep(.04,.59,Wear.z)*(1.-.87*burnished);
    float chip=smoothstep(.52,.99,Wear.z);
    float3 patinated=col*float3(.69,.51,.33)+float3(.041,.019,.006)*ao;
    col=lerp(col,lerp(patinated,col*1.21+.055*reflected*ao,chip),scab);
    col*=1.-.254*Wear.y*(1.-.88*burnished);
}
if (Shipyard.z>.5 && m>3.5 && m<6.5 && TideA<.5) {
    float exposed=smoothstep(.13,.87,Occl);
    float horn=smoothstep(5.4,5.94,m);
    float dermis=1.-abs(m-5.);
    float trans=Shipyard.z==2.?saturate(dermis)*smoothstep(.048,.161,Tint.r-1.46*Tint.g):0.;
    // Simulate light scattered through the red fan between the ribs. The
    // fine irregularities follow the moving membrane, never the screen.
    float light=dot(n,normalize(float3(.57,-.37,.75)));
    float rim=.37+.41*exposed+.25*abs(light);
    float mottling=.56+.46*Wear.x+.48*Wear.y-.25*Wear.z;
    float3 scatter=float3(.077,.004,.009)*trans*rim*mottling;
    float3 bounce=c*fill*(.29+.122*horn)*(.39+.71*ao);
    float strength=Tide.z<0.?1.:lerp(.45,.76,Sector.x+Sector.y);
    col+=strength*(scatter+bounce);
    col+=reflected*ao*(.042+.051*f)*(.18+Wear.x*.47)*(1.-.7*horn);
}
col*=1.-.144*DampFilm.x;
col+=reflected*ao*(.024+.131*f)*DampFilm.x;
col+=float3(.171,.21,.25)*(.43*DampFilm.y+.28*DampFilm.z*f);
float power=Coord1.x;
if(m>3.5 && m<5.5)power*=1.+Impact.z*4.;
float3 em=c*power;
if(m>8.5 && m<10.5) {
    float xx=Coord2.x+Coord2.y*.997;
    float2 st=float2(xx*(m<9.5?.41:.37),Coord3.x*(m<9.5?.2611:.2825));
    float2 id=floor(st);
    float2 bank=floor(id*float2(.157,.126));
    float2 pane=abs(frac(st)-.5);
    float pick=frac(sin(dot(id,float2(75.87,93.86)))*4758.53);
    float unit=frac(sin(dot(bank,float2(32.17,35.12)))*17293.);
    float floorLight=frac(sin(dot(float2(bank.x,id.y),float2(43.17,5.48)))*3493.);
    float office=(1.-smoothstep(.38,.45,pane.x))*(1.-smoothstep(.26,.36,pane.y));
    float blind=step(.71,pick*.67+unit*.27+floorLight*.24)*(.16+.63*frac(17.*pick));
    float3 light=lerp(float3(.69,.804,1.),float3(1.,.658,.351),unit);
    em+=office*(light*blind*.58+float3(.006,.014,.023));
    col*=.33+.28*office;
}
if(m>10.5 && m<13.5) {
    col=ambient*(.43+.37*ao)+coat*.028;
    if(m<11.5){
        float fac=saturate(Strata.x*.78);
        col=col*(.33+.91*fac);
        float3 snowSky=lerp(float3(.041,.082,.128),float3(.164,.251,.355),fac);
        col=lerp(col,snowSky*(.5+.57*hemi),Strata.y);
    }
    float fog=1.-smoothstep(0.,139.,Coord3.x);
    col+=float3(.01,.021,.037)*fog;
}
em+=Impact.x*float3(.82,.22,.088)*(.27+.43*f);
em+=Impact.y*float3(.18,.47,.61)*(.04+f*.42+step(.24,power)*.93);
return max(0.,col+em*(1.-TideA));

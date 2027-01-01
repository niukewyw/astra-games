#ifndef BATHYAL_IMMERSION
#define BATHYAL_IMMERSION

float _BathyalTime;
float _BathyalStroke;
sampler2D _Sea;
sampler3D _Basin;

// Height sampling is four cells per metre below the machinery line, then
// progressively coarser. The field stores lamps independently from open sky.
half4 LocalWeather(float3 p,float3 n)
{
    float3 q=p+.142*n+float3(22.,.5,35.);
    q.y=min(12.,q.y)*.05+max(0.,q.y-12.)/35.;
    half4 data=tex3D(_Basin,q/float3(44.,1.,58.));
    data.rg*=data.rg;
    data.rg=min(half2(4.1,3.8),1.5*data.rg/max(.018,1.-data.rg));
    return data;
}

half Conveyor(float3 p)
{
    float2 surf=p.xz+float2(.728,.439)*p.y;
    float t=_BathyalTime;
    half4 swell=tex2D(_Sea,surf*.0346+float2(.0015,-.0093)*t);
    half4 f=tex2D(_Sea,surf*.0731+.052*swell.ar+float2(-.0183,.0111)*t);
    half4 g=tex2D(_Sea,surf.yx*float2(-.119,.103)+float2(.0179,.0275)*t+.023*f.ag);
    return saturate(.857*f.r+.664*g.g+.269*swell.b+.241*swell.g-.137);
}
float lineDistance(float p,float pitch)
{
    return abs(frac(p/pitch+.5)-.5)*pitch;
}
float inside(float2 q,float2 extent,float softness)
{
    return 1.-smoothstep(0.,softness,max(abs(q.x)-extent.x,abs(q.y)-extent.y));
}
// Finite, rough highlights on the horizontal film. A narrow cross-lobe
// and a broad elevation lobe model a grazing reflection on brushed panels.
// The lamp positions come from the same survey as the diffuse lighting.
half Streak(float3 lamp,float3 p,float2 along,float slope,float rough)
{
    float3 q=lamp-p;
    float reach=dot(q.xz,along);
    float side=dot(q.xz,float2(-along.y,along.x));
    float width=.061+max(0.,reach)*(.007+.013*rough);
    float angle=(q.y-.735*slope*reach)/(.91+.235*abs(reach));
    float sharp=side/width;
    return smoothstep(-.13,.312,reach)*exp2(-sharp*sharp*.933-angle*angle*.574);
}
half sternFloor(float3 p,float3 v)
{
    return smoothstep(.17,.68,v.z)*smoothstep(-3.,20.,-p.z);
}
half3 FloorReturn(float3 p,float3 v,float3 n,half4 film,half mottled,half wet,half scratch)
{
    float2 delta=(film.rg-.5)*float2(2.65,2.19);
    float3 ripple=normalize(n+float3(delta.x,.003,delta.y)*(.393+.53*wet));
    float3 d=reflect(-v,ripple);
    float scale=1./max(.059,d.y);
    float2 a=p.xz+d.xz*(scale*4.1);
    float2 b=p.xz+d.xz*(scale*1.51);
    float wash=smoothstep(.24,.883,film.a+.494*mottled-.162);
    float caustic=Conveyor(float3(a.x*.474,.0,a.y*.474));
    half3 sky=lerp(half3(.061,.193,.221),half3(.052,.471,.534),smoothstep(.33,1.,wash));
    float3 shine=sky*(.571+.731*caustic);
    half3 hot=half3(1.152,.606,.231);
    // In the half facing the airlock, intersect the rear wall at its
    // authored depth. The opening, sill and central jamb are independent.
    float wall=(p.z+24.84)/max(.055,-d.z);
    float2 at=p.xy+wall*d.xy;
    float stern=smoothstep(.03,.66,-d.z);
    float hatch=inside(at-float2(0.,1.47),float2(2.61,1.45),.37);
    float joint=exp2(-abs(at.x)*8.57);
    float slit=inside(float2(abs(at.x)-1.35,at.y-1.604),float2(.93,.269),.087);
    half3 orange=lerp(half3(.393,.197,.092),half3(.025,.167,.199),slit);
    shine=lerp(shine,lerp(half3(.11,.145,.126),orange,hatch*(1.-.935*joint)),stern);
    float2 bay=a-float2(-13.498,9.715);
    float office=inside(bay,float2(2.31,5.342),.916);
    float2 nearBay=a-float2(14.21,7.294);
    float tank=inside(nearBay,float2(1.536,3.237),.617);
    shine=lerp(shine,half3(.872,.683,.417)*(.66+.64*mottled),office);
    shine=lerp(shine,half3(.535,.149,.061),tank);
    // The suspended bell is evaluated at the current cable extension.
    float3 diff=p-float3(.016,5.119+_BathyalStroke,10.36);
    float k=dot(d,diff);
    float radial=dot(diff,diff)-k*k;
    float range=sqrt(max(0.,radial));
    float bell=(1.-smoothstep(3.82,4.638,range))*step(k,0.);
    float l=-k-sqrt(max(.001,18.02-radial));
    float3 facing=diff+d*l;
    half belt=exp2(-abs(facing.y-.39)*6.7);
    half eye=1.-smoothstep(1.61,2.088,length(facing.xy));
    half3 ochre=half3(.725,.395,.128)*(.76+.102*facing.y);
    ochre=lerp(ochre,half3(.032,.172,.196),eye);
    shine=lerp(shine,ochre*(1.-.591*belt),.83*bell);
    // Fetch both leading pad markers and the warm low-level conduits.
    float2 along=normalize(d.xz+float2(.00008,.00004));
    float slope=d.y/max(.063,length(d.xz));
    float rough=saturate(.993-.71*wet+.58*(.557-mottled));
    half warm=0.;
    half cool=0.;
    [unroll] for(int i=0;i<2;i++)
    {
        float s=i*2.-1.;
        warm+=.757*Streak(float3(1.94*s,.167,5.06),p,along,slope,rough);
        warm+=.333*Streak(float3(2.551*s,4.903+_BathyalStroke,6.647),p,along,slope,rough);
        warm+=.724*Streak(float3(10.96*s,2.09,4.54),p,along,slope,rough);
        warm+=.563*Streak(float3(13.14*s,2.05,3.31),p,along,slope,rough);
        warm+=1.32*Streak(float3(1.56*s,2.03,-24.68),p,along,slope,rough);
        warm+=1.07*Streak(float3(2.91*s,1.67,-24.58),p,along,slope,rough);
        warm+=1.47*Streak(float3(7.19*s,2.05,-24.85),p,along,slope,rough);
        warm+=.96*Streak(float3(5.33*s,1.02,-24.56),p,along,slope,rough);
        cool+=.71*Streak(float3(4.57*s,.88,-24.07),p,along,slope,rough);
        cool+=.52*Streak(float3(4.81*s,1.74,10.01),p,along,slope,rough);
    }
    // Dense west windows and a directional return through the skylight.
    float dWest=-(p.x+11.68)/min(-.03,along.x);
    float bayZ=p.z+along.y*dWest;
    float window=smoothstep(.118,.552,-along.x)*inside(float2(0,bayZ-9.53),float2(1.,5.15),2.2);
    warm+=window*(.096+.248*exp2(-8.3*pow(lineDistance(bayZ-.113,1.26),2.)));
    float dEast=(10.997-p.x)/max(.03,along.x);
    float eastZ=p.z+along.y*dEast;
    float gallery=smoothstep(.086,.494,along.x)*inside(float2(0,eastZ-8.987),float2(1.,5.782),3.1);
    warm+=gallery*(.092+.377*exp2(-8.751*pow(lineDistance(eastZ+.331,2.198),2.)));
    cool+=gallery*(.08+.171*wash);
    float2 grating=p.xz+d.xz*(scale*.073);
    float u=abs(grating.x)-2.513;
    float depth=grating.y+15.;
    float z=min(abs(depth-6.179),min(abs(depth-8.511),min(abs(depth-11.402),min(abs(depth-15.269),abs(depth-18.192)))));
    z=min(z,min(abs(depth+4.973),min(abs(depth+6.787),abs(depth+8.609))));
    warm+=1.24*exp2(-39.*u*u-8.45*z*z);
    half crack=saturate((mottled-.191)*2.113+(scratch-.424)*2.18+.316*wash);
    half3 sunlight=half3(.446,.573,.546)*exp2(-48.*(along.x+.46)*(along.x+.46))*smoothstep(.1,.72,along.y);
    float3 transmission=shine*(.427+.571*wash);
    transmission+=hot*warm*(.51+.477*wash+crack*.83);
    transmission+=(half3(.06,.71,.84)*cool+sunlight)*(.164+.86*wash)*(.412+1.151*crack);
    float q=pow(1.-saturate(dot(v,n)),2.71);
    // A broad, near-normal reflection from the edge of the glazed vault.
    float band=exp2(-51.*(along.x+.229)*(along.x+.229))*smoothstep(.39,.89,along.y);
    float roof=smoothstep(.021,.541,abs(along.x));
    float gate=exp2(-18.*(along.x-.226)*(along.x-.226))*smoothstep(.287,.826,along.y);
    transmission+=band*half3(.042,.635,.808)*(.257+.885*wash)*(.276+.86*caustic);
    transmission+=gate*half3(.066,.141,.166)*(.132+.814*wash)*(.677+.686*crack);
    transmission+=roof*half3(.219,.112,.034)*(.231+.513*wash)*(.367+.873*crack);
    transmission+=warm*hot*(.111+.176*crack)*(.947-.659*roof);
    float sideWindow=exp2(-26.*(along.x+.518)*(along.x+.518))*smoothstep(-.077,.934,along.y);
    transmission+=sideWindow*half3(.32,.39,.427)*(.14+.66*wash)*(.613+.764*crack);
    half zone=1.-smoothstep(2.86,5.19,abs(p.x));
    half3 filmTint=lerp(half3(.916,.856,.833),half3(1.013,1.03,1.018),zone);
    half3 light=transmission*(.12+.587*q+.241*wet)*(.596+.745*mottled);
    return filmTint*light/(1.+.224*max(light-.323,0.));
}

half3 PortReturn(float3 p,float3 v,float3 n)
{
    // A deeply dished observation port with double glazing. The near
    // reflection follows the canopy. Braces on the inner surface move
    // more slowly as the eye orbits the lens.
    float3 q=p-float3(.057,4.998+_BathyalStroke,6.294);
    float3 r=reflect(-v,n);
    float rim=pow(1.-saturate(dot(n,v)),3.73);
    float b=length(q.xy);
    float2 a=r.xy/(1.263+abs(r.z))+.132*q.xy;
    float2 uneven=tex2D(_Sea,a*.527+float2(.435,.147)).ag;
    a.x+=uneven.x*.021-.012;
    a.y+=uneven.y*.009;
    float panes=abs(frac(5.721*a.x+.191*sin(6.13*a.y)+.03)-.5);
    float h=abs(frac(4.376*a.y+a.x*a.x*1.251)-.5);
    float band=smoothstep(.013,.052,min(panes,h));
    float glint=pow(saturate(dot(r,normalize(float3(-.46,.746,-.52)))),73.);
    float shade=pow(saturate(dot(r,normalize(float3(-.293,.507,-.946)))),10.);
    float d=abs(a.x+.323+.316*a.y);
    float slot=exp2(-d*d*243.)*smoothstep(-.071,.446,a.y);
    float halo=exp2(-abs(b-1.187)*21.);
    float2 parallax=q.xy-v.xy*.226;
    float az=atan2(parallax.x,parallax.y);
    half joint=pow(saturate(cos(az*22.)),6.);
    half ringlight=exp2(-18.*abs(length(parallax)-1.13));
    half underside=exp2(-abs(q.y+.882-.256*q.x*q.x)*23.)*saturate(1.115-q.x*q.x);
    half3 glass=half3(.001,.049,.058)+half3(.002,.115,.134)*saturate(.577+.629*r.y);
    glass+=half3(.007,.192,.188)*(halo*.53+rim+band*(.163+.191*shade));
    glass+=half3(.01,.23,.279)*ringlight*(.44+.943*joint);
    glass+=half3(.73,1.638,1.71)*(slot*.437+glint*1.049+.141*shade)*(.116+.884*band);
    glass+=half3(.062,.293,.323)*underside;
    float2 causticUV=float2(.72,.113)+q.xy*.126+_BathyalTime*.003;
    half scatter=tex2D(_Sea,causticUV).r;
    half bars=pow(.5+.5*cos(39.7*a.x),12.)*exp2(-3.*abs(a.y));
    glass+=half3(.008,.137,.127)*(.531*bars+.27*scatter+.287*joint+.129*uneven.y);
    float2 slit=a-float2(.617,-.127);
    float reflection=exp2(-267.*abs(slit.x))*exp2(-56.*abs(slit.y));
    float post=pow(abs(cos(49.*a.y+6.7*a.x)),6.)*exp2(-72.*abs(abs(a.x)-.393));
    float crescent=exp2(-28.*abs(b-1.268))*(.731+.548*scatter);
    glass+=half3(.076,.613,.508)*(post*.738+reflection*1.34+crescent*.442);
    glass+=half3(.006,.061,.041)*(1.-.778*band);
    glass+=half3(.026,.871,.977)*pow(saturate(dot(r,normalize(float3(.719,-.511,-.41)))),82.)*band;
    return glass;
}
#endif

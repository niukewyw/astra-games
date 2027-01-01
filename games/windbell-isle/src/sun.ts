// Linear scene radiance. Sky, ambient occlusion, lamps and direct lighting are
// shared by the solid geometry and terrain passes, including the mirrored view.
export const atmosphere=/*glsl*/`
  uniform float clockT,sunset,night,ringing;
  uniform vec3 sun,hero,carried;
  uniform vec4 chimes[3];
  uniform sampler2D weather,pepper,shadows,coverMap,nearShadow;
  uniform sampler2D lamps;
  uniform mat4 lightMatrix,nearMatrix;
  uniform vec2 shadowPix;
  uniform float withNear;
  const float PI=3.14159265359;
  float sat(float x){return clamp(x,0.,1.);}
  float hash(vec2 p){return fract(52.982*fract(dot(p,vec2(.06711056,.00583715))));}
  float lum(vec3 c){return dot(c,vec3(.229,.687,.084));}
  float noon(){return 1.-night-sunset;}
  float f5(float x){float a=x*x;return x*a*a;}
  vec3 linear(vec3 c){return c*(c*(c*.305306011+.682171111)+.012522878);}
  vec3 sunlight(){
    return mix(mix(vec3(1.977,1.774,1.466),vec3(2.39,1.094,.457),sunset),vec3(.117,.173,.286),night);
  }
  vec3 upper(){
    return mix(mix(vec3(.45,.681,.968),vec3(.249,.288,.384),sunset),vec3(.041,.076,.143),night);
  }
  vec3 haze(){
    return mix(mix(vec3(.196,.767,1.313),vec3(1.11,.623,.357),sunset),vec3(.042,.083,.163),night);
  }
  vec3 air(vec3 c,vec3 p){
    vec3 d=p-cameraPosition;
    float dist=length(d);
    float mu=sat(dot(normalize(d),sun));
    float h=exp(-max(.0,p.y)*.041);
    float mie=pow(mu,12.);
    vec3 sky=haze()+sunlight()*(.24*mie+.422*pow(mu,120.));
    float fog=1.-exp(-max(.0,dist-4.)*(.000817+.000741*h+.001419*mie));
    fog+=.72*(1.-fog)*smoothstep(210.,695.,dist);
    fog+=.126*(1.-fog)*smoothstep(25.,121.,dist)*exp(-max(p.y,.0)*.214);
    if(noon()>.5){
      vec3 cerulean=mix(vec3(.028,.324,1.016),vec3(.12,.598,1.092),h*.877);
      cerulean+=sunlight()*(.048*mie+.333*pow(mu,96.));
      float distanceFog=smoothstep(101.,577.,dist);
      sky=mix(sky,cerulean,smoothstep(36.,204.,dist));
      fog=min(.917,.426*fog+.289*distanceFog+.17*smoothstep(249.,411.,dist));
      // More blue skylight reaches the shadow side of a distant hill.
      c*=vec3(1.-.382*distanceFog,1.-.094*distanceFog,1.);
    }
    return mix(c,sky,sat(fog));
  }
  vec3 cloudTex(vec3 d,float bias){
    float yaw=atan(d.x,-d.z)-atan(sun.x,-sun.z);
    float elev=asin(clamp(d.y,-1.,1.));
    float sunH=asin(clamp(sun.y,.08,.97));
    float alt=elev<sunH?.047+.756*max(.0,elev)/sunH:
      .803+.768*(elev-sunH)/(1.5708-sunH);
    vec2 uv=vec2(.5966+yaw/(PI*2.)+sin(clockT*.004)*.003,.5+alt/PI);
    vec3 col=textureLod(weather,uv,bias).rgb;
    vec3 day=linear(col)*1.69;
    float cloud=smoothstep(.47,.968,col.r);
    float hot=1.-smoothstep(.02,.92,d.y);
    vec3 evening=mix(vec3(.058,.079,.165),vec3(1.451,.579,.26),cloud*.68+.32*hot);
    evening=mix(evening,day*vec3(1.37,.829,.551),.327);
    float depthSky=smoothstep(.021,.734,d.y);
    vec3 blue=mix(vec3(.154,.747,2.57),vec3(.023,.188,1.346),depthSky);
    float density=smoothstep(.671,.983,col.r/(.171+.829*col.b));
    vec3 puff=mix(vec3(.219,.696,1.364),vec3(1.714,2.449,3.231),smoothstep(.447,.982,col.r));
    vec3 noonCloud=mix(blue,puff,density);
    noonCloud*=.95+.107*col.b;
    vec3 outC=mix(noonCloud,evening,sunset);
    outC=mix(outC,vec3(.008,.015,.046)+day*vec3(.032,.054,.093),night);
    return mix(haze(),outC,smoothstep(-.02,.104,d.y));
  }
  vec3 clouds(vec3 dir){
    vec3 d=normalize(dir);
    vec3 c=cloudTex(d,0.);
    float m=sat(dot(d,sun));
    vec2 stars=d.xz/(max(.16,d.y)+.78)*328.;
    float sparkle=step(.9915,hash(floor(stars)))*(1.-smoothstep(.0,.206,length(fract(stars)-.5)));
    c+=sparkle*(.73+.19*sin(clockT*1.34+stars.x))*night*smoothstep(.06,.25,d.y);
    c+=sunlight()*(pow(m,74.)*.19+pow(m,1460.)*.387);
    if(night>.01){
      // Compute the illuminated limb of a waning moon on a small celestial
      // sphere. The low-frequency albedo integrates over its visible disk.
      vec3 east=normalize(cross(sun,vec3(0.,1.,0.)));
      vec3 north=cross(east,sun);
      vec2 q=vec2(dot(d,east),dot(d,north))/.0218;
      float h=dot(q,q);
      vec3 lunar=vec3(.638,.805,1.);
      c+=lunar*(.087*pow(m,271.)+.144*exp(-h*.172)+.381*exp(-h*.831));
      if(h<1.15&&m>.99){
        float z=sqrt(max(.0,1.-h));
        vec3 g=textureLod(pepper,q*.192+vec2(.773,.257),.84).rgb;
        float maria=smoothstep(.341,.672,g.b+.081*q.y);
        float falloff=sat(dot(vec3(q,z),normalize(vec3(.709,.381,.713))));
        vec3 albedo=mix(vec3(.721,.753,.818),vec3(1.,.989,.917),maria);
        vec3 disk=albedo*(vec3(.121,.158,.224)+lunar*sqrt(falloff)*2.163)*(.849+.439*g.g);
        c=mix(c,disk,1.-smoothstep(.963,1.058,h));
      }
    }else c+=vec3(22.,18.,14.)*smoothstep(.999884,.99995,m);
    return c;
  }
  vec2 coverUV(vec3 p){return vec2(p.x,24.-p.z)/224.+.5;}
  float overhead(vec2 uv){
    return 135.-.5-190.*textureLod(coverMap,uv,0.).x;
  }
  float skyVisibility(vec3 p,vec3 n){
    vec2 mid=coverUV(p);
    if(max(abs(mid.x-.5),abs(mid.y-.5))>.474)return 1.;
    float cover=0.;
    // Samples around the receiving surface, weighted toward the normal,
    // approximate sky occlusion from walls, eaves, trees and adjoining alleys.
    vec2 side=vec2(n.x,-n.z);
    for(int i=0;i<8;i++){
      float a=float(i)*2.4;
      vec2 axis=vec2(cos(a),sin(a));
      float radius=.515+float(i)*.629;
      float top=overhead(mid+(side*.453+axis*radius)/224.);
      float cosA=max(-.283,dot(axis,side));
      cover+=smoothstep(.18,radius*1.87+.18,top-p.y)*(.524+.398*max(0.,n.y)+cosA);
    }
    return clamp(1.-cover*.111,.22,1.);
  }
  // Depth differences are measured in the light's 473.5 m orthographic
  // frustum. Narrow contact shadows keep the sub-texel reconstruction below.
  // A separate search picks up the roof when the centre ray misses the eave.
  float penumbra(vec3 s,float contact,float angular){
    vec2 probe=vec2(.00277,.00064);
    const mat2 turn=mat2(-.73737,.67549,-.67549,-.73737);
    float gap=0.;
    float spread=.0093+.0064*night+.0039*sunset;
    for(int i=0;i<8;i++){
      float radius=.392+.417*float(i);
      float height=s.z-textureLod(shadows,s.xy+probe*radius,0.).x;
      gap=max(gap,height*473.5);
      probe=turn*probe;
    }
    if(gap<6.2)return contact;
    float radius=clamp(gap*spread,.076,1.917);
    // The reflected image and main eye share the same light-space offsets.
    // Bias rises with radius, limiting self-shadow on a sloping receiver.
    float angle=.704*hash(floor(s.xy*22711.));
    vec2 tap=vec2(cos(angle),sin(angle))*radius/224.;
    float vis=0.;
    float bias=.16+angular*.92;
    for(int i=0;i<22;i++){
      float a=sqrt((float(i)+.5)/22.);
      float d=textureLod(shadows,s.xy+tap*a,0.).x;
      float h=(s.z-d)*473.5-bias*a*radius;
      vis+=1.-smoothstep(.021,.16,h);
      tap=turn*tap;
    }
    return mix(contact,vis/22.,smoothstep(.076,.226,gap*spread));
  }
  float sampleShadow(vec3 p,vec3 n){
    float shadow=1.;
    vec3 s=(lightMatrix*vec4(p+n*.043+sun*.018,1.)).xyz*.5+.5;
    if(max(abs(s.x-.5),abs(s.y-.5))<.496){
      float angular=1.-abs(dot(n,sun));
      float z=s.z-.000041-.000049*angular;
      vec2 pixel=s.xy/shadowPix-.5;
      vec2 base=(floor(pixel)+.5)*shadowPix;
      vec2 a=fract(pixel);
      float lit=0.;
      for(int i=-1;i<=2;i++)for(int j=-1;j<=2;j++){
        vec2 off=vec2(float(i),float(j));
        vec2 w=clamp(2.-abs(off-a),0.,1.);
        float d=textureLod(shadows,base+off*shadowPix,0.).r;
        lit+=w.x*w.y*smoothstep(-.000107,.000039,d-z);
      }
      shadow=lit/9.;
      float bound=max(abs(s.x-.5),abs(s.y-.5));
      if(shadowPix.x<.0004&&bound<.489)shadow=penumbra(s,shadow,angular);
      shadow=mix(shadow,1.,smoothstep(.441,.493,bound));
    }
    if(withNear>.5&&shadow>.012){
      vec3 q=(nearMatrix*vec4(p+n*.009,1.)).xyz*.5+.5;
      float edge=max(max(abs(q.x-.5),abs(q.y-.5)),abs(q.z-.5));
      if(edge<.498){
        float sh=0.;
        for(int j=0;j<6;j++){
          float a=float(j)*2.4;
          vec2 shift=vec2(cos(a),sin(a))*(.29+.232*float(j))*.000846;
          float h=textureLod(nearShadow,q.xy+shift,0.).r;
          sh+=smoothstep(-.000323,.000087,h-q.z+.000124);
        }
        shadow*=mix(sh/6.,1.,smoothstep(.411,.495,edge));
      }
    }
    return shadow;
  }
  vec3 lampLight(vec3 p,vec3 n){
    float f=night+.387*sunset;
    if(f<.004)return vec3(0.);
    vec2 coord=(p.xz+vec2(80.,72.))/208.;
    if(max(abs(coord.x-.5),abs(coord.y-.5))>.497)return vec3(0.);
    vec4 v=textureLod(lamps,coord,0.);
    vec3 dir=v.xyz-p;
    float d2=dot(dir,dir)+.42;
    float light=1.88*sat(dot(n,dir)*inversesqrt(d2)+.17)/d2;
    vec3 flux=vec3(1.609,.686,.224)*f*light*v.w;
    // The bell chamber is high above the nearest ground lantern. A radial
    // source behind the cornice gives each column a warm inward-facing rim.
    vec2 tower=p.xz+vec2(1.,52.);
    vec2 side=abs(tower);
    float radius=max(side.x,side.y);
    if(p.y>28.&&radius<12.){
      float a=min(side.x,side.y);
      vec3 L=vec3(-tower.x,48.14-p.y,-tower.y);
      float chamber=(.531+sat(dot(n,normalize(L+vec3(.001)))))*(1.-smoothstep(3.43,9.84,length(L)));
      float edge=abs(radius-4.81);
      float flange=exp(-.179*(a-3.731)*(a-3.731)-.098*(p.y-38.18)*(p.y-38.18)-.765*edge*edge);
      float crown=exp(-.061*(p.y-52.737)*(p.y-52.737)-.164*edge*edge);
      flux+=vec3(.867,.594,.284)*f*(.847*chamber+.376*flange+.197*crown)*(1.+ringing*.873);
    }
    // Warm lights on the upper galleries, and blue reflected light from
    // the leaded rosettes. Attenuation is restricted to each building.
    if(p.y>16. && p.z< -34. && abs(p.x)<43.){
      vec3 portal=p-vec3(-1.,21.1,-44.8);
      flux+=vec3(.551,.291,.146)*exp(-.069*dot(portal,portal))*f;
      vec2 q=abs(p.xz-vec2(-27.46,-51.79));
      float facing=max(q.y*.98,q.x*.776);
      if(facing<10.){
        float face=(facing-5.4)*(facing-5.4);
        float ring=exp(-.409*face-.153*(p.y-32.9)*(p.y-32.9));
        float rose=exp(-.059*dot(q,q)-.144*(p.y-41.8)*(p.y-41.8));
        flux+=f*(vec3(.319,.174,.073)*ring+vec3(.264,.471,.516)*rose);
      }
      vec2 E=p.xz-vec2(21.41,-52.017);
      if(max(abs(E.x),abs(E.y))<10.){
        vec2 x=E-vec2(1.87,-2.);
        vec2 y=E-vec2(-2.561,2.087);
        float l=exp(-.123*dot(x,x)-.018*(p.y-43.)*(p.y-43.));
        float r=exp(-.144*dot(y,y)-.032*(p.y-39.)*(p.y-39.));
        float arch=exp(-.017*dot(E,E)-.029*(p.y-29.3)*(p.y-29.3));
        flux+=f*(vec3(.512,.303,.154)*(l+r)+vec3(.193,.224,.281)*arch);
      }
    }
    vec3 well=vec3(0.,9.548,9.)-p;
    float d=dot(well,well);
    if(d<105.)flux+=vec3(.632,1.993,2.167)*f*(.24+sat(dot(n,normalize(well))))/(1.36+d*.323);
    for(int i=0;i<3;i++){
      vec3 delta=chimes[i].xyz-p;
      float d=dot(delta,delta);
      if(d<20.&&chimes[i].w>.1){
        float light=(.31+sat(dot(n,normalize(delta))))*(1.-smoothstep(6.,20.,d))/(d+.36);
        flux+=vec3(1.13,.691,.21)*(light*f);
      }
    }
    // Position comes from the actual moving lamp, including pitch and roll.
    vec3 pocket=carried-p;
    float dLamp=dot(pocket,pocket);
    if(dLamp<7.84&&carried.y>.021){
      float flicker=.971+.046*sin(8.974*clockT+carried.x+carried.z);
      float a=(.135+sat(dot(n,normalize(pocket))))/(.117+dLamp);
      flux+=vec3(1.24,.629,.224)*(.216*f*flicker*a*(1.-smoothstep(2.,7.84,dLamp)));
    }
    return flux;
  }
`

export const materialLight=/*glsl*/`
  uniform highp sampler2DArray boards;
  uniform highp sampler2DArray relief;
  vec3 texel(vec2 uv,float layer){
    return texture(boards,vec3(uv,layer)).rgb;
  }
  vec3 perturb(vec2 uv,float layer,vec3 p,vec3 n,float strength){
    vec3 q=texture(relief,vec3(uv,layer)).rgb*2.-1.;
    vec3 s=dFdx(p),t=dFdy(p);
    vec2 a=dFdx(uv),b=dFdy(uv);
    vec3 c=cross(t,n),d=cross(n,s);
    vec3 tx=c*a.x+d*b.x,ty=c*a.y+d*b.y;
    float k=inversesqrt(max(1.e-19,max(dot(tx,tx),dot(ty,ty))));
    return normalize(n*max(.41,q.z)+strength*k*(q.x*tx+q.y*ty));
  }
  vec3 ambient(vec3 n){
    vec3 ground=mix(vec3(.338,.298,.249),vec3(.238,.131,.061),sunset);
    ground=mix(ground,vec3(.033,.034,.052),night);
    return mix(ground,upper(),sat(n.y*.59+.414));
  }
  vec3 specular(vec3 n,vec3 v,float rough,vec3 f0){
    vec3 halfV=normalize(v+sun);
    float nv=clamp(dot(n,v),.002,1.);
    float nl=sat(dot(n,sun));
    float nh=sat(dot(n,halfV));
    float r=max(.047,rough*rough);
    float h=1.+nh*nh*(r*r-1.);
    float d=r*r/(PI*h*h+.00001);
    float k=(1.+rough)*(1.+rough)*.125;
    float weight=d/(4.*mix(nv,1.,k)*mix(nl,1.,k)+.00003);
    return min(vec3(9.),(f0+(1.-f0)*f5(1.-sat(dot(v,halfV))))*weight*nl);
  }
  vec3 radiance(vec3 p,vec3 n,vec3 faceN,vec3 v,vec3 col,float rough,float metal,float ao,float sky,float shade,int k){
    vec3 f0=mix(vec3(.036),col,metal);
    float nv=sat(dot(n,v)),nl=sat(dot(n,sun));
    vec3 ld=col*(1.-metal);
    vec3 spec=specular(n,v,rough,f0);
    float rim=f5(1.-nv);
    vec3 env=mix(vec3(.054,.039,.031),upper(),smoothstep(-.55,.31,reflect(-v,n).y));
    vec3 bounce=ld*ambient(n);
    vec3 through=vec3(0.);
    vec3 brdf=ld*nl;
    bool leaf=k==11||k==22||k==12||k==14||k==31;
    if(leaf){
      float back=pow(sat(dot(-v,sun)),5.);
      float scatter=.34*sat(dot(-sun,n))+.11+.375*back;
      brdf=ld*(.726*nl+.169);
      through=ld*scatter*vec3(1.26,.988,.669);
      spec*=.231;
      bounce*=1.417;
      if(k==11||k==22)bounce+=ld*vec3(.134,.219,.106)*noon();
      rim*=.018;
      f0*=.233;
    }
    if(k==15||k==24||k==26){
      vec3 wrap=vec3(sat((dot(n,sun)+.38)/1.38),sat((dot(n,sun)+.17)/1.17),sat((dot(n,sun)+.11)/1.11));
      brdf=ld*mix(vec3(nl),wrap,.728);
      bounce*=vec3(1.231,1.134,1.057);
      // Subsurface diffusion softens the silhouette at the jaw and hands.
      rim*=.056+.286*smoothstep(-.23,.838,n.y);
      f0*=k==26?.983:.46;
      spec*=k==26?1.329:.572;
      float ear=pow(sat(dot(sun,-v)),2.1)*sat(dot(sun,-n));
      through=vec3(.18,.031,.012)*ld*ear;
    }
    if(k==17||k==7||k==21||k==27||k==35||k==38||k==39){
      rim*=k==27?.374:.158;
      spec*=k==27?.741:.361;
      f0*=k==27?.841:.492;
      float nap=pow(1.-nv,2.);
      bounce+=ambient(n)*nap*ld*(k==27?.047:.416);
    }
    if(k==16){
      spec*=.35;
      f0*=.474;
      rim*=.253;
      through=col*pow(sat(dot(sun,-v)),3.)*.648;
    }
    if(metal>.17||k==6||k==18){
      vec3 r=reflect(-v,n);
      vec3 sampleEnv=cloudTex(vec3(r.x,abs(r.y),r.z),rough*6.+1.5);
      env=mix(ambient(n)*.33,sampleEnv,smoothstep(-.11,.219,r.y)*(.43+.57*sky));
      env*=1.-rough*.56;
    }
    bounce+=env*(f0+(1.-f0)*rim)*(.973-.563*rough);
    float direct=shade*(.66+.34*ao);
    vec3 lit=(brdf+spec+through)*sunlight()*direct;
    vec3 indirect=(bounce*sky+lampLight(p,n)*ld)*ao;
    return lit+indirect;
  }
`

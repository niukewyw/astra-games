import {atmosphere,materialLight} from './sun'
// Keep grass and blossoms identical in the large scene shader and the instanced one.
const petals=/*glsl*/`
      float petals=floor(vUV.x*.25+.5);
      vec2 q=vUV-vec2(petals*4.,0.);
      float a=atan(q.x,q.y),r=length(q);
      float f=cos(a*petals+sin(a*3.+.618)*.297);
      float end=.927+.061*sin(4.*a+2.418)-.377*pow(.5-.5*f,3.);
      if(r>end)discard;
      vec3 pollen=vec3(1.,.647,.062)*(.774+grit.r*.426);
      base=mix(pollen,base*(.608+.377*smoothstep(.204,.872,r)+.076*f),smoothstep(.216,.297,r));
      n=normalize(n+vec3(q,.141)*.163*f);
      rough=.674;
`
const blades=/*glsl*/`
      n=normalize(mix(n,vec3(0.,1.,0.),.659));
      if(k==12){
        base=grey(base,.074)*(.679+.189*detail.b)*vec3(.792,1.126,.966)+vec3(.026,.013,.031);
        ao*=.67+.346*vUV.y;
      }
`
export const pasture=atmosphere+materialLight+/*glsl*/`
  varying vec3 vPaint,vInk,vN,vP;
  varying vec2 vUV;
  vec3 grey(vec3 col,float mixBy){return mix(col,vec3(lum(col)),mixBy);}
  void main(){
    int k=int(vInk.x+.3);
    vec3 p=vP,n=normalize(vN),v=normalize(cameraPosition-p);
    if(dot(n,v)<0.&&k!=12)n=-n;
    vec3 normalG=n,base=vPaint;
    float ao=vInk.y,rough=.78;
    float shade=sampleShadow(p,n),sky=1.;
    if(k==31){
      sky=skyVisibility(p,n);
      vec4 grit=texture2D(pepper,vec2(p.x+p.z*.37,p.y+p.z)*.286);
      ${petals}
    }else{
      vec4 detail=texture2D(pepper,p.xz*.081+p.y*vec2(.021,.063));
      ${blades}
    }
    vec3 rgb=radiance(p,n,normalG,v,linear(clamp(base,0.,1.)),rough,0.,ao,sky,shade,k);
    if(k==12){
      float blob=exp(-dot(p.xz-hero.xz,p.xz-hero.xz)*5.4)*sat(1.-(hero.y-p.y)*.53);
      rgb*=1.-.127*blob*step(p.y,hero.y+.092);
    }
    gl_FragColor=vec4(air(rgb,p),1.);
  }
`
export const solid=atmosphere+materialLight+/*glsl*/`
  varying vec3 vPaint,vInk,vN,vP,vLocal;
  varying vec2 vUV;
  uniform float soaked;
  uniform vec4 sightline;
  uniform sampler2D sprays,woodland,portraitMap,residents,hairSheet,rooms,neighbours;
  vec3 grey(vec3 col,float mixBy){return mix(col,vec3(lum(col)),mixBy);}
  vec2 masonry(vec3 p,vec3 n){
    vec3 q=abs(n);
    return q.y>.72?p.xz:vec2(q.x>q.z?p.z:p.x,p.y);
  }
  void main(){
    int k=int(vInk.x+.3);
    vec3 p=vP,n=normalize(vN+vec3(.0,.000001,.0)),v=normalize(cameraPosition-p);
    float dist=length(cameraPosition-p);
    if(dot(n,v)<0.&&k!=22&&k!=12)n=-n;
    vec3 normalG=n;
    vec3 base=vPaint;
    float ao=vInk.y,rough=.78,metal=.0,emission=.0;
    vec3 emit=vec3(0.);
    int nativeKind=k;
    if(k==46){
      vec4 canopy=texture2D(woodland,vUV);
      vec2 local=fract(vUV*2.);
      float edge=max(abs(local.x-.5),abs(local.y-.5));
      if(canopy.a<.296+smoothstep(.454,.499,edge)*.684)discard;
      vec3 crown=canopy.rgb;
      float g=lum(crown);
      base*=mix(vec3(g),crown,.864)*vec3(.871,1.113,1.102);
      float tip=smoothstep(.17,.97,local.y);
      base+=vec3(.018,.057,.024)*tip;
      ao*=.91+.16*tip;
      k=11;
    }
    if(k==29){
      vec4 strand=texture2D(hairSheet,vUV);
      if(strand.a<.368)discard;
      base*=.636+.794*strand.r;
      k=16;
    }
    if(sightline.w>0.&&dist<26.&&(k==22||k==11||k==10||k==21||k==38||k==47||k==33)){
      vec3 axis=sightline.xyz-cameraPosition;
      float u=dot(p-cameraPosition,axis)/max(dot(axis,axis),.01);
      if(u>-.1&&u<1.096){
        vec3 offset=p-cameraPosition-axis*clamp(u,0.,1.);
        float reach=sightline.w*(.718+.282*sat(u))+.781*(1.-sat(u));
        float width=length(offset*vec3(.859,1.,.859));
        float keep=smoothstep(.669*reach,reach+.417,width);
        keep*=smoothstep(.647,1.426,dist);
        keep=mix(keep,1.,smoothstep(.881,1.096,u));
        if(keep<.001||keep<.999&&hash(gl_FragCoord.xy)>keep)discard;
      }
    }
    if(k==22&&nativeKind!=46){
      vec4 fan=texture2D(sprays,vUV);
      if(fan.a<.369)discard;
      float lightness=lum(fan.rgb);
      float leafEdge=clamp((fan.a-.341)*1.618,0.,1.);
      base*=mix(vec3(lightness),fan.rgb,.828)*vec3(1.129,1.154,1.22);
      base*=1.+(1.-leafEdge)*.178;
      n=normalize(n+vec3(fan.g-fan.r,lightness-.314,fan.b-fan.g)*1.127);
      ao=mix(ao,ao*1.238,smoothstep(.173,.491,lightness));
    }
    vec4 detail=texture2D(pepper,p.xz*.081+p.y*vec2(.021,.063));
    vec4 grit=texture2D(pepper,vec2(p.x+p.z*.37,p.y+p.z)*.286);
    float shade=sampleShadow(p,n);
    float sky=1.;
    if(k!=12&&k!=14&&k!=22&&k!=11&&dist<150.)sky=skyVisibility(p,n);
    if(k==1){
      vec2 uv=masonry(p,n)/2.72;
      vec3 plaster=texel(uv,0.);
      float age=.466+1.526*lum(plaster);
      base=grey(base,.298)*min(1.14,age)*(.927+.119*detail.g+.044*grit.b);
      float soak=smoothstep(.54,.87,detail.r+.15*grit.b);
      base*=1.-.238*soak;
      base*=.79+.207*sky;
      rough=.833;
      n=perturb(uv,0.,p,n,.79);
    }else if(k==44){
      vec2 uv=vUV/4.271;
      vec3 stone=texel(uv,11.);
      float wet=1.-smoothstep(.114,2.541,p.y);
      float shadow=1.-smoothstep(.0,.617,sky);
      float level=lum(stone);
      base=grey(base,.129)*(.506+.964*grey(stone,.752));
      base*=.793+.222*detail.b+.137*grit.b;
      float stain=smoothstep(.414,.739,detail.g*.646+grit.b*.354);
      base=mix(base,base*vec3(.547,.674,.611),stain*(.323+.577*wet+.16*shadow));
      base*=vec3(1.-.28*wet,1.-.216*wet,1.-.194*wet);
      rough=.821-.58*wet;
      n=perturb(uv,11.,p,n,.826);
    }else if(k==2||k==13){
      vec2 uv=masonry(p,n);
      float layer=k==2?1.:2.;
      uv/=k==2?3.667:2.938;
      vec3 stone=texel(uv,layer);
      float wet=smoothstep(.561,.87,detail.r+.14*grit.g);
      base=grey(base,.424)*(k==2?mix(stone,vec3(lum(stone)),.55)*1.414+.192:stone*1.317+.032);
      if(k==2)base*=vec3(.881,.947,1.06);
      base=mix(base,base*vec3(.61,.677,.486),wet*.531);
      base*=.844+.211*detail.g+.064*grit.b;
      rough=.795-.367*wet;
      n=perturb(uv,layer,p,n,k==2?.712:.916);
      if(k==13)ao*=.916+.088*smoothstep(.0,.4,distance(p.xz,hero.xz));
    }else if(k==3||k==10){
      vec2 uv=k==3?vUV/vec2(.84,1.426):vUV/1.55;
      float layer=k==3?4.:5.;
      vec3 grain=texel(uv,layer);
      base=grey(base,.263)*(.284+1.441*grain);
      base*=.896+.193*detail.b;
      rough=.612+.164*grit.a;
      n=perturb(uv,layer,p,n,.76);
    }else if(k==4){
      vec2 uv=vUV/vec2(3.933,3.82);
      vec3 tile=texel(uv,3.);
      vec3 pigment=grey(base,.168);
      float value=.116+1.648*lum(tile);
      base=pigment*value;
      if(pigment.r>pigment.g){
        base=mix(base,tile,.261);
        base=base*vec3(1.063,1.06,1.054)+vec3(.094,.093,.051);
      }else base+=vec3(.043,.086,.041);
      base*=.906+.153*detail.g+.074*grit.b;
      ao*=.785+.21*smoothstep(.1,.63,value);
      rough=.689;
      n=perturb(uv,3.,p,n,.945);
    }else if(k==5||k==20){
      vec4 oxide=texture2D(pepper,vLocal.xz*2.96+vLocal.y*.762);
      float wear=smoothstep(.453,.839,oxide.b*.464+oxide.g*.536);
      float large=float(k==20);
      metal=mix(.689,.912,large)-.261*wear;
      base*=.866+.23*oxide.b;
      base=mix(base,k==20?vec3(.397,.309,.217):vec3(.256,.168,.121),wear*.235);
      rough=mix(.407,.258,large)+wear*.217;
    }else if(k==36){
      // The ray hits a virtual room beyond the leaded glazing. The textile
      // hangs just behind the glass, so it moves less than the back wall.
      vec3 side=normalize(cross(vec3(0.,1.,0.),normalG));
      float nv=max(.024,dot(normalG,v));
      vec2 axis=vec2(dot(v,side),v.y);
      float id=floor(vPaint.r*4.);
      vec2 home=vec2(mod(id,2.),floor(id*.5));
      vec2 ray=axis/max(.158,nv);
      vec2 uv0=vUV-.5;
      vec2 rear=uv0*vec2(.327,.517)-ray*.419;
      vec2 corner=max(abs(rear)-.465,vec2(.0));
      float edge=length(corner);
      float grain=texture2D(pepper,vUV*vec2(1.98,.074)+vPaint.gb).g;
      float dust=smoothstep(.42,.825,grain*.537+grit.r*.463);
      vec2 inside=.50+.949*clamp(rear,-.503,.503);
      if(vPaint.g<.371)inside.x=1.-inside.x;
      vec3 back=linear(texture2D(rooms,(inside+home)*.5).rgb);
      vec3 panels=linear(texel(rear*.833,4.))*vec3(.631,.414,.233);
      back=mix(back,panels,smoothstep(.003,.061,edge));
      vec2 gauze=uv0-ray*vec2(.048,.034);
      float fold=.568+.269*sin(gauze.x*42.+cos(gauze.y*6.13))+sin(gauze.x*78.)*.114;
      float gather=.31+vPaint.b*.39-.104*gauze.y*gauze.y;
      float curtain=smoothstep(gather-.036,gather+.031,abs(gauze.x)+.036*fold);
      float tint=.36+.639*step(.279,vPaint.b);
      float roomLight=(.278+vPaint.g*.71)*(.167+.758*sunset+1.464*night)*tint;
      vec3 linenLight=vec3(.404,.255,.142)*fold;
      vec3 colorIn=mix(back,linenLight,curtain)*roomLight;
      float border=smoothstep(.306,.511,max(abs(uv0.x),abs(uv0.y)));
      vec2 tile=floor(vUV*vec2(2.,3.));
      vec2 bend=texture2D(pepper,(vUV+tile)*.36+vPaint.gb).gb-.5;
      n=normalize(n+.053*(side*bend.x+vec3(0.,bend.y,0.))+.013*(grit.gba-.5));
      vec3 r=reflect(-v,n);
      vec3 skyColor=cloudTex(vec3(r.x,abs(r.y),r.z),1.916);
      float skyLight=smoothstep(-.031,.319,r.y)*(.296+.704*sky);
      vec3 reflection=mix(ambient(n)*.163,skyColor,skyLight);
      float f=.064+.736*f5(1.-nv);
      base=vec3(.099,.135,.159)*(.517+.18*fold)+vec3(.104,.091,.061)*dust;
      emit=colorIn*(1.-f)*(.864-.433*border)+reflection*f*.938;
      metal=.029;rough=.153+.29*dust+.054*border;
      ao=1.-.456*border;
    }else if(k==6){
      vec2 uv=masonry(p,n);
      vec2 tilt=texture2D(pepper,uv*.27).gb-.5;
      n=normalize(n+vec3(tilt.x,tilt.y,tilt.x*.7)*.088);
      vec3 r=reflect(-v,n);
      vec2 par=vec2(r.x+r.z,r.y)*.489;
      float room=texture2D(pepper,uv*.105+par*.326).g;
      float curtain=texture2D(pepper,(uv+par)*vec2(.672,.038)).b;
      float pane=smoothstep(.41,.615,room*.395+curtain*.605);
      base=mix(vec3(.097,.118,.145),base*.382,pane);
      rough=.148+.107*grit.b;metal=.294;
      vec3 horizon=cloudTex(vec3(r.x,abs(r.y),r.z),2.);
      emit+=horizon*(.046+.044*room)*smoothstep(-.17,.23,r.y)*(.31+.69*sky);
      emit+=vec3(1.073,.517,.169)*(.135+.236*pane)*(night+.417*sunset);
    }else if(k==40){
      float x=2.*vUV.x-1.,t=vUV.y;
      float span=abs(x);
      float axis=t*158.-span*11.+span*span*3.+1.3*sin(t*12.);
      float grad=1.-smoothstep(.24,2.39,fwidth(axis));
      float barb=sin(axis*6.283)*grad;
      float slit=sin(axis*1.7321+.671*sin(axis*1.76))*.48+sin(axis*.97)*.47;
      if(span>.817&&span*1.083+slit*.114>1.149&&t>.198)discard;
      float ridge=1.-smoothstep(.011,.047,span);
      float border=smoothstep(.57,.998,span);
      vec3 r=reflect(-v,n);
      vec3 sheen=mix(vec3(.177,.432,.476),vec3(.103,.257,.446),t);
      base*=.968+.048*barb+.062*slit+.091*x-.106*border;
      base=mix(base,vec3(.982,.858,.624),ridge*.574);
      float scatter=.174+.203*sat(dot(-v,sun));
      emit+=linear(base)*upper()*scatter*(.71+.34*t);
      emit+=sheen*(.069+.257*f5(1.-sat(dot(n,v))))*(1.-span);
      n=normalize(n+.041*vec3(barb,slit,barb*.292));
      rough=.423+.162*span;
    }else if(k==41||k==42){
      vec3 r=reflect(-v,n);
      float x=vUV.x,y=vUV.y;
      vec3 skyColor=cloudTex(vec3(r.x,abs(r.y),r.z),1.44);
      float f=.079+.837*f5(1.-sat(dot(v,n)));
      vec3 dye=linear(base);
      float fall=smoothstep(.07,.36,x)*(1.-smoothstep(.68,.963,x));
      float gleam=pow(sat(dot(r,normalize(vec3(-.47,.712,.508)))),27.);
      float stria=sin(x*51.471+sin(y*47.331)+7.*y);
      float gloss=.767+.188*fall+.041*stria;
      if(k==41){
        vec2 p=vUV*vec2(9.7,57.);
        float sparkle=step(.978,hash(floor(p)))*(1.-smoothstep(.047,.28,length(fract(p)-.5)));
        float end=smoothstep(.694,.99,y);
        float curve=.50+.342*sin((y-.387)*4.726);
        float eye=length(vec2((x-.5)*.557,(y-.826)*1.138));
        float gilt=1.-smoothstep(.006,.024,abs(eye-.131));
        float lobe=1.-smoothstep(.057,.159,eye);
        float rim=1.-smoothstep(.026,.093,min(min(x,1.-x),(1.-y)*3.17));
        base=mix(base,vec3(.114,.095,.279),sat(.782*rim+.463*end+.499*lobe));
        base*=.786+.286*fall;
        float goldLine=(1.-smoothstep(.002,.014,abs(.956-y)))*.831;
        goldLine+=.731*(1.-smoothstep(.003,.029,abs(curve-x)))*smoothstep(.216,.764,y);
        base=mix(base,vec3(.91,.728,.391),sat(gilt+goldLine));
        base=mix(base,vec3(.517,.991,.896),1.-smoothstep(.018,.071,eye));
        dye=linear(base)*gloss;
        emit+=sparkle*vec3(1.31,1.43,1.72)*(.49+.46*sin(x*21.+clockT*3.344));
        base*=.897-.268*(1.-fall);
      }
      emit+=(k==42?.489:.377)*dye*(.864+.317*night+.276*gleam)+skyColor*f*.457+vec3(1.294,1.246,1.037)*gleam*.521;
      rough=k==42?.157:.277;metal=.214;
    }else if(k==43){
      float bead=step(.173,abs(vUV.x-.5));
      base=mix(base,vec3(.996,.727,.387),bead*.661);
      emit+=linear(base)*.197;
      rough=.537;
    }else if(k==33){
      vec2 a=vUV*vec2(1.76,3.47);
      float cord=sin((vUV.x*3.+vUV.y*51.4)*6.283);
      base*=.813+.238*texel(a,9.)+.081*cord;
      rough=.85;
      n=perturb(a,9.,p,n,.63);
    }else if(k==48){
      vec2 uv=vec2(vLocal.x+vLocal.z,vLocal.y);
      float f=sin(uv.x*8.4+uv.y*13.77)*sin(uv.y*13.77-uv.x*8.4);
      float lead=1.-smoothstep(.073,.172,abs(f));
      vec3 r=reflect(-v,n);
      base*=.816+.216*f;
      base=mix(base,vec3(.12,.129,.154),lead);
      vec3 pane=mix(vec3(.073,.354,.726),vec3(.979,.308,.156),smoothstep(-.45,.727,f));
      vec3 glass=cloudTex(vec3(r.x,abs(r.y),r.z),1.733);
      emit=pane*(1.-lead)*(.117+.274*sunset+.886*night)+glass*sat(r.y)*.139;
      rough=.237;metal=.148;
    }else if(k==47){
      vec2 uv=vUV;
      float canvas=lum(texel(uv*vec2(.912,3.14),9.));
      float band=smoothstep(.952,.965,uv.y)+1.-smoothstep(.036,.049,uv.y);
      float seam=smoothstep(.914,.966,abs(fract(uv.x*4.)-.5)*2.);
      float weathering=texture2D(pepper,uv*vec2(.613,2.46)).r;
      base=mix(base,vec3(.776,.441,.148),band*.6)*(.74+.314*canvas+.071*weathering-.138*seam);
      n=perturb(uv,9.,p,n,.476);
      float back=sat(dot(sun,-n));
      emit+=linear(base)*sunlight()*(.217+.517*back)*(.671+.329*shade);
      rough=.882;
    }else if(k==49){
      // Wax bloom, fine pits in the skin and a warm blush towards the light.
      vec4 flecks=texture2D(pepper,(p.xy+vec2(.472,.71)*p.z)*1.697);
      vec4 freckle=texture2D(pepper,(p.xy+vec2(.612,-.271)*p.z)*3.326);
      float blush=smoothstep(.091,.862,.5*n.y+.42+.3*flecks.g);
      float pore=smoothstep(.796,.908,freckle.g+.053*freckle.b);
      base*=mix(vec3(.869,.816,.763),vec3(1.061,1.048,1.11),blush);
      base*=.879+.192*flecks.b+.062*freckle.a;
      base=mix(base,vec3(.697,.552,.238),.386*pore);
      n=normalize(n+(freckle.rba-.5)*.058);
      rough=.268+.121*flecks.g+.128*pore;
      ao*=.647+.353*smoothstep(-.56,.74,n.y);
      emit+=linear(base)*vec3(.114,.074,.048)*(.54+.46*blush)*(.174+.826*sky);
    }else if(k==50){
      vec2 st=vUV*vec2(.693,1.183);
      float hem=1.-smoothstep(.017,.026,min(vUV.y,1.-vUV.y));
      float stitch=step(.57,fract(vUV.x*53.))*(1.-smoothstep(.001,.007,abs(vUV.y-.947)));
      vec3 flax=texel(st,9.);
      vec4 wear=texture2D(pepper,st*.72);
      float line=1.-smoothstep(.004,.012,min(vUV.x,1.-vUV.x));
      base=mix(base,vec3(.825,.614,.307),hem*.91+.59*stitch);
      base*=.412+.769*lum(flax)+.197*wear.r-.139*line;
      n=perturb(st,9.,p,n,.684);
      rough=.846;
      emit+=linear(base)*sunlight()*(.041+.288*sat(dot(-v,sun)))*shade;
    }else if(k==35||k==38||k==39){
      vec2 uv=vUV;
      vec2 q=uv-.5;
      float edge=min(.5-abs(q.x),.5-abs(q.y));
      vec3 gold=vec3(.853,.665,.33);
      vec3 thread=texel(uv*vec2(1.454,2.681),9.);
      float line=abs(fract(uv.x*6.)-.5);
      float seam=smoothstep(.465,.492,line);
      float age=texture2D(pepper,vUV*vec2(1.63,.875)).r;
      if(k==35){
        vec2 g=q*vec2(1.,1.76);
        g.y+=.164;
        float r=length(g);
        float an=atan(g.y,g.x);
        float border=abs(.056-min(.5-abs(q.x),1.61*(.5-abs(q.y))));
        float frame=1.-smoothstep(.006,.01,border);
        frame+=.709*(1.-smoothstep(.001,.005,abs(border-.021)));
        // A compass rosette, a brass meridian and two tapering wings.
        float petals=pow(abs(cos(an*4.)),6.);
        float sun=1.-smoothstep(.061+.136*petals,.068+.136*petals,r);
        float decoration=1.-smoothstep(.005,.009,abs(r-.183));
        float rays=1.-smoothstep(.007,.01,abs(r-.211));
        float arc=step(.0,g.y)*(1.-smoothstep(.005,.016,abs(abs(g.x)-.28+.47*g.y+.07*sin(4.9*g.y))));
        arc*=1.-smoothstep(.27,.511,g.y);
        float drop=1.-smoothstep(.026,.036,abs(g.x)+.594*abs(g.y-.561));
        float stamp=sat(sun+frame+decoration*1.24+rays*(.5+.5*cos(an*33.))+arc+drop);
        base=mix(base,gold,stamp*.918);
      }
      if(k==38){
        // Reinforced corners, reef bands and canvas seams.
        float brace=1.-smoothstep(.003,.011,abs(edge-.026));
        base*=1.-.152*seam-.181*brace;
        base*=.873+.131*smoothstep(.0,.14,edge);
      }
      float scuff=.627+.413*lum(thread)+.132*age;
      base*=scuff;
      rough=.839;
      vec3 geometry=normalize(cross(dFdx(p),dFdy(p))+vec3(.00000001));
      n=normalize(mix(n,geometry,.423));
      n=perturb(uv*vec2(1.454,2.681),9.,p,n,.719);
      emit+=linear(base)*sunlight()*sat(dot(-v,sun))*.242*shade;
    }else if(k==7||k==21||k==17||k==27){
      bool leather=k==27;
      vec2 uv=k==17||k==27?vec2(vLocal.x+vLocal.z*.528,vLocal.y+vLocal.z*.373)*1.111:vUV*1.636;
      float layer=leather?10.:9.;
      vec3 thread=texel(uv,layer);
      float level=lum(thread);
      base=grey(base,k==17?.169:.213)*(.39+level*(leather?1.731:.867));
      vec2 threadUV=uv*vec2(671.,584.);
      float weave=sin(threadUV.x*6.28+sin(threadUV.y*3.14))*.066+cos(threadUV.y*6.28)*.072;
      float visible=1.-smoothstep(.22,.62,length(fwidth(threadUV)));
      base*=1.+weave*visible;
      n=perturb(uv,layer,p,n,leather?.638:.614);
      rough=leather?.456:.764;
      if(k==21||k==7)emit+=linear(base)*.247*shade*sat(dot(-v,sun));
    }else if(k==30){
      float a=vUV.x*6.2831853;
      float f=sin(a*18.)+.57*sin(a*37.242+vUV.y*5.08);
      vec3 V=normalize(v+n*.00001);
      n=normalize(n+vec3(cos(a)*f,.045,-sin(a)*f)*.058+(grit.rgb-.5)*.083);
      float vertical=smoothstep(.0,.26,vUV.y)*(1.-smoothstep(.64,1.,vUV.y));
      float shape=length(vec2(dot(n,V)-1.,vUV.y-.461));
      vec3 reflection=reflect(-V,n);
      vec3 scene=cloudTex(vec3(reflection.x,abs(reflection.y),reflection.z),1.84);
      float fresnel=.057+.773*f5(1.-sat(dot(V,n)));
      float candle=exp(-shape*shape*37.);
      float flicker=.846+.098*sin(8.974*clockT+p.x+p.z)+.069*sin(17.611*clockT+p.y);
      float dawn=.048+.552*sunset+1.07*night;
      emit=vec3(3.68,1.631,.488)*dawn*flicker*(vertical*(.496+.101*f)+candle*1.776+.102);
      emit+=scene*fresnel*(.157+.713*sky);
      base=vec3(.299,.327,.294)*(.562+.581*grit.g)+vec3(.292,.206,.113)*vertical;
      rough=.171;metal=.142;
    }else if(k==53){
      // Shell lettering on a lacquered, scalloped direction board.
      vec2 st=vUV;
      float fill=texel(st,12.).r;
      float edge=texel(st+vec2(.0013,-.0017),12.).r;
      vec3 ink=vec3(1.,.859,.553)*(.881+.219*grit.r);
      base*=.83+.27*grit.g;
      base=mix(base*.51,base,1.-max(0.,edge-fill));
      base=mix(base,ink,fill);
      rough=.481-.153*fill;metal=.074+.284*fill;
      float warmth=night+.331*sunset;
      emit+=fill*linear(ink)*(.193+.272*warmth);
      emit+=warmth*vec3(.006,.013,.023);
    }else if(k==51||k==52){
      // Backlit enamel and raised, engraved gilding. The opaque numerals
      // use a separate material, so they actually occlude the light.
      vec2 u=abs(p.xz+vec2(1.,52.));
      float radius=length(vec2(min(u.x,u.y),p.y-37.23));
      float warmth=night+.416*sunset;
      float enamel=texture2D(pepper,vec2(u.x+u.y,p.y)*.513).r;
      if(k==51){
        vec3 skyLight=vec3(.082,.297,.366);
        vec3 faceLight=vec3(.748,.482,.211);
        float paper=smoothstep(.651,.823,base.r);
        float band=1.-smoothstep(.012,.688,abs(radius-2.395));
        float falloff=mix(.772,1.,band)*(.843+.217*enamel);
        emit+=mix(skyLight,faceLight,paper)*falloff*(.093+warmth*.642+ringing*.36);
        base*=.87+.186*enamel;
        rough=.294;metal=.085;
      }else{
        float edge=f5(1.-sat(dot(n,v)));
        emit+=linear(base)*(.072+.189*warmth+.154*ringing)+edge*.113*upper();
        rough=.248+.081*enamel;metal=.764;
      }
    }else if(k==8){
      emit=vec3(2.58,1.218,.329)*(.34+night+.38*sunset);
      base*=.631;
      rough=.302;
    }else if(k==31){
      ${petals}
    }else if(k==45){
      vec2 tc=p.xz*.031;
      vec3 weight=pow(abs(n),vec3(3.7));
      weight/=max(.01,weight.x+weight.y+weight.z);
      vec3 q=p/16.43+.082*(detail.gba-.517);
      vec3 rock=texel(q.zy,6.)*weight.x+texel(q.xz,6.)*weight.y+texel(q.xy,6.)*weight.z;
      vec4 stone=texture2D(pepper,p.xz*.121+p.y*.026);
      float mass=detail.g*.487+grit.b*.196+.317*stone.g;
      float slope=smoothstep(.548,.869,n.y+.207*(mass-.464)+.157*(rock.g-.42));
      float sand=smoothstep(.319,.913,detail.b+.216*stone.r);
      vec3 turf=mix(vec3(.282,.536,.151),vec3(.604,.731,.281),sand);
      turf=mix(turf,base,.204)*(.746+.409*mass);
      float hill=texture2D(pepper,tc).b;
      turf*=mix(vec3(1.034,1.032,.924),vec3(.619,.866,.799),smoothstep(.416,.852,hill));
      vec3 meadow=texel(p.xz*.139,7.);
      turf*=.82+.41*meadow;
      float trail=smoothstep(.22,.774,vUV.x+.374*(grit.g-.5));
      vec3 chalk=vec3(.759,.683,.466)*(.827+.489*stone.b);
      turf=mix(turf,chalk,trail);
      float seam=sin(p.y*3.12+p.x*.174+p.z*.209+detail.g*4.51);
      vec3 exposed=mix(vec3(.334,.381,.407),vec3(.799,.757,.691),mass);
      exposed*=(.56+.96*rock)*(.981+.031*seam+.049*grit.a);
      exposed*=.682+.318*smoothstep(-.1,1.411,p.y);
      base=mix(exposed,turf,slope*smoothstep(.39,2.664,p.y));
      float distanceTint=smoothstep(123.,301.,length(p.xz));
      base=mix(base,vec3(.141,.381,.327),distanceTint*.329);
      ao*=.841+.194*mass;
      n=normalize(n+(rock.gbr-.411)*(.637-.456*slope)+.181*(stone.gba-.5));
      rough=.939;
    }else if(k==9||k==28){
      vec3 blend=pow(abs(n),vec3(5.));
      blend/=max(.01,blend.x+blend.y+blend.z);
      vec3 tc=p/(k==28?19.717:5.629);
      vec2 uv=masonry(p,n)/(k==28?19.717:5.629);
      vec3 crag=texel(tc.zy,6.)*blend.x+texel(tc.xz,6.)*blend.y+texel(tc.xy,6.)*blend.z;
      base=grey(base,.487)*(.241+1.621*crag);
      float moss=smoothstep(.63,1.026,n.y+.196*detail.g+.18*grit.a);
      base=mix(base,vec3(.267,.313,.151)*(.672+detail.r*.617),moss);
      if(k==28){
        float trees=smoothstep(.45,.891,n.y+.201*detail.r+.279*grit.g)*smoothstep(.09,6.82,p.y);
        vec3 scrub=mix(vec3(.083,.142,.097),vec3(.271,.336,.233),detail.g)*(.617+.82*grit.g);
        base=mix(base,scrub,trees);
        base*=.641+.417*detail.g;
      }else{
        float plane=sin(p.y*16.73+p.x*2.227+p.z*1.573+detail.r*3.);
        float crack=1.-smoothstep(.059,.187,abs(plane+.417*grit.g));
        float pool=1.-smoothstep(.04,.297,p.y);
        base*=.952+.294*detail.r-.223*crack;
        base=mix(base,vec3(.216,.243,.119)*(.63+.749*grit.b),pool*.342);
      }
      base*=mix(vec3(.42,.531,.517),vec3(1.),smoothstep(-.14,1.251,p.y));
      rough=mix(.18,.91,smoothstep(.13,.694,p.y));
      n=perturb(uv,6.,p,n,.864);
    }else if(nativeKind==46){
      // Keep the cool shadow side of each species distinct at distance.
      base=grey(base,.119)*(.664+.396*detail.g);
      rough=.856;
    }else if(k==11||k==22){
      float mottled=texture2D(pepper,p.xy*.109+p.z*.042).b;
      bool blossom=base.r>base.g*1.13;
      vec3 fresh=vec3(.229,.483,.216)+vec3(.098,.131,.168)*mottled;
      if(!blossom)base=mix(base*vec3(.697,1.012,1.145),fresh,.385);
      base=grey(base,.051)*(.731+.44*mottled+.099*detail.b);
      ao*=.811+.191*max(n.y,.0);
      rough=.591;
    }else if(k==12||k==14){
      ${blades}
    }else if(k==37){
      // Moist occluded oral cavity, upper incisors and recessed tongue.
      float edge=1.-smoothstep(.007,.019,abs(vUV.x));
      float tooth=1.-smoothstep(.278,.375,vUV.y+.012*cos(vUV.x*852.)+.04*abs(vUV.x)*71.);
      float split=pow(.5+.5*cos(vUV.x*829.),18.);
      base=mix(vec3(.116,.034,.029),vec3(.609,.516,.411),edge*tooth*(.963-.128*split));
      base+=vec3(.118,.032,.024)*smoothstep(.56,.93,vUV.y);
      rough=.62;ao=.461;
    }else if(k==15||k==24||k==26){
      if(k!=15){
        vec2 uv=vUV;
        vec3 skin=uv.x>3.?texture2D(neighbours,vec2(uv.x-4.,uv.y)).rgb:uv.x>1.?texture2D(residents,vec2(uv.x-2.,uv.y)).rgb:texture2D(portraitMap,uv).rgb;
        base=mix(vPaint,skin,clamp(vInk.y,0.,1.));
        float under=1.-smoothstep(-.089,-.058,vLocal.y);
        float jaw=1.-smoothstep(-.96,.013,normalG.y);
        ao=.998-.51*jaw*under;
        base*=1.-.082*jaw*under;
      }
      vec4 pores=texture2D(pepper,vec2(vLocal.x+vLocal.z*.325,vLocal.y+vLocal.z*.295)*16.31);
      base*=.972+.053*pores.a;
      if(k==15){
        float neck=smoothstep(.401,.489,vLocal.y)*(1.-smoothstep(.537,.592,vLocal.y));
        float chin=neck*smoothstep(.461,.511,vLocal.y);
        float scm=.5+.5*sin((abs(vLocal.x)-.431*vLocal.y)*164.);
        ao*=1.-neck*.184-chin*.437;
        base*=1.-neck*(.072+.043*scm)-.132*chin;
      }
      if(k==26){
        vec2 q=vPaint.xy;
        float rr=length(q),edge=smoothstep(.78,1.02,rr);
        float iris=1.-smoothstep(.885,1.093,rr);
        float pupil=1.-smoothstep(.305,.434,rr);
        float ray=texture2D(pepper,vec2(atan(q.x,q.y)*.88,rr*.062)).g;
        float absorb=.581+.398*smoothstep(.03,.42,1.-vPaint.z);
        base*=1.+iris*(.24*ray-.227)-.227*iris*edge;
        base=mix(base,vec3(.042,.028,.021),pupil*.927);
        ao*=absorb;
        // Wet conjunctiva against the lower lid. The broad sky and light
        // glint are on a clear curved film above the iris.
        float tear=1.-smoothstep(.016,.121,vPaint.z);
        vec3 skyvec=reflect(-v,n);
        float gleam=pow(sat(dot(skyvec,normalize(vec3(.41,.72,.474)))),94.);
        emit+=upper()*absorb*(.249*gleam+.063*tear);
        rough=.164+.036*edge;
      }else{
        rough=.483+.099*pores.g;
        n=normalize(n+(pores.rbg-.5)*.046);
      }
    }else if(k==16){
      float strand=texture2D(pepper,vec2(vUV.x*4.071,vUV.y*.039)).b;
      base*=.621+.685*strand;
      rough=.382+.163*strand;
      vec3 tangent=normalize(dFdx(p)*dFdy(vUV.x)-dFdy(p)*dFdx(vUV.x)+vec3(.000000001));
      float a=dot(tangent,normalize(sun+v));
      float sheen=pow(sat(1.-a*a),23.);
      emit+=sheen*strand*sunlight()*(.026+.091*linear(base))*shade*(.052+sat(dot(sun,n)));
    }else if(k==18){
      vec4 wave=texture2D(pepper,p.xz*.387+p.y*.16+clockT*vec2(.074,-.033));
      vec2 disk=p.xz-vec2(0.,9.);
      float a=floor(atan(disk.x,disk.y)*1.2732395+.5)*.785398;
      vec2 fall=disk-vec2(sin(a),cos(a))*1.837;
      float radius=length(fall),phase=radius*46.-clockT*15.39+wave.g*1.81;
      float ring=(1.-smoothstep(.05,1.02,radius));
      vec2 slope=sin(phase)*ring*.173*normalize(fall+.001);
      n=normalize(n+(wave.bga-.5)*.282+vec3(slope.x,0.,slope.y));
      base=vec3(.171,.391,.397)*(.677+wave.g*.417);
      rough=.107;metal=.316;
      vec3 r=reflect(-v,n);
      vec3 sky=cloudTex(vec3(r.x,abs(r.y),r.z),2.);
      emit+=sky*(.071+.617*f5(1.-sat(dot(v,n))))*(.23+.77*shade);
      float foam=(1.-smoothstep(.028,.367,radius))*(.213+.787*wave.b);
      foam+=smoothstep(.65,1.14,sin(phase+.712))*ring*.253*wave.g;
      if(p.y<7.)emit+=foam*(.54*upper()+sunlight()*(.057+.487*shade));
    }else if(k==19||k==23){
      emit=linear(base)*(k==19?1.036:2.939)+vec3(.148,.311,.241)*f5(1.-sat(dot(v,n)));
      rough=.136;metal=.316;
    }else base=grey(base,.18);
    if(soaked>.004&&(k==17||k==27||k==16||k==15||k==24)){
      float owned=1.-smoothstep(.48,.896,length(p.xz-hero.xz));
      float wet=owned*sat(soaked*1.44+.054*detail.r-.026-.269*max(p.y-hero.y,.0));
      bool skin=k==15||k==24;
      base*=1.-wet*(skin?.071:.317);
      rough=mix(rough,skin?.286:.329,wet);
      n=normalize(n+(grit.bgr-.5)*wet*.084);
    }
    vec3 rgb=radiance(p,n,normalG,v,linear(clamp(base,0.,1.)),rough,metal,ao,sky,shade,k)+emit;
    if(k==9){
      float tide=.116+.064*sin(clockT*2.124+p.z)+.061*detail.g+.091*grit.g;
      rgb=mix(rgb,ambient(n)*1.51+sunlight()*.378*shade,.52*(1.-smoothstep(.019,.161,abs(p.y-tide))));
    }
    if(k<15||k==18){
      float blob=exp(-dot(p.xz-hero.xz,p.xz-hero.xz)*5.4)*sat(1.-(hero.y-p.y)*.53);
      rgb*=1.-.127*blob*step(p.y,hero.y+.092);
    }
    if(nativeKind==45||nativeKind==46){
      float distant=smoothstep(153.,293.,length(p.xz));
      rgb=mix(rgb,air(rgb,p),.719+.649*distant);
      float fade=smoothstep(106.,347.,dist);
      rgb=mix(rgb,vec3(.063,.431,.799),noon()*(.027+.262*fade));
    }else rgb=air(rgb,p);
    gl_FragColor=vec4(rgb,1.);
  }
`

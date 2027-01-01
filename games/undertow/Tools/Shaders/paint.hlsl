// All coordinates in assembled part space, so chips stay anchored to moving armour.
float3 p=float3(Coord2,Coord3.x);
float3 c=pow(max(float3(.0001,.0001,.0001),Tint.rgb),2.2);
float m=Coord1.y;
if(m>30.5)return float3(.053,.051,.052)*(1.-smoothstep(116.,187.,length(Coord2)));
float salt=gn.noise(p*1.53)*.54+gn.noise(p*4.61)*.27+gn.noise(p*12.03)*.19;
float scratch=gn.noise(p*float3(4.9,4.9,.68));
float waterline=smoothstep(.56,.86,scratch);
float grain=gn.noise(p*21.4);
float glint=Coord3.y;
if (m<1.5) {
    float chip=smoothstep(.91,1.12,salt*.72+grain*.24+glint*.53);
    c=lerp(c,float3(.135,.155,.17),chip*.82);
    c=lerp(c,float3(.48,.47,.41),smoothstep(.99,1.17,salt+.45*glint)*.78);
    c*=.84+.34*salt-.14*waterline;
    c+=float3(.066,.027,.012)*smoothstep(.77,.91,grain*.31+scratch*.69)*(1.2-Occl);
}
if (Shipyard.x>.5 && m<1.5){
    // Cured hull paint, drawn metal and exposed primer have distinct
    // values. Keep the polish of the hydraulic rods even on a worn frame.
    float burnished=smoothstep(.81,.94,Coord0.x)*(1.-smoothstep(.17,.36,Coord0.y));
    float exposed=saturate(.75*glint+.37*(1.-Occl));
    float glaze=smoothstep(.55,.82,Wear.x)*smoothstep(.26,.91,Occl);
    float pock=Wear.z;
    float grime=Wear.y*(1.-.88*burnished);
    float3 steel=lerp(float3(.189,.164,.139),float3(.447,.437,.405),exposed);
    float3 oxide=lerp(float3(.057,.024,.013),float3(.151,.065,.023),Wear.x);
    c*=lerp(.723+.51*Wear.x,1.,burnished);
    c=lerp(c,c*float3(.778,.613,.501),grime*.79);
    c+=float3(.023,.02,.016)*glaze;
    c=lerp(c,oxide,smoothstep(.06,.63,pock)*.89);
    c=lerp(c,steel,smoothstep(.60,.91,pock)*.96);
    c*=lerp(.81,1.,smoothstep(.085,.81,Occl));
}
if(m>3.5 && m<6.5) {
    float plate=smoothstep(5.45,5.9,m);
    float skin=saturate(1.-abs(m-5.));
    float bloom=smoothstep(.535,.813,.65*Wear.x+.35*Wear.y);
    float seams=smoothstep(.46,.71,Wear.z);
    float pore=smoothstep(.76,.91,.59*salt+.41*grain);
    float thin=0.;
    if(Shipyard.z==2.)thin=skin*smoothstep(.054,.157,Tint.r-1.54*Tint.g);
    // Pale deposits cling to the lifted edges of shell and horn. Avoid
    // painting the same chalky white spots into wet hide and soft tissue.
    c*=clamp(.602+.74*Wear.x+.43*Wear.y,.713,1.51);
    c*=1.-seams*(.138+.059*plate);
    c+=float3(.076,.064,.047)*(bloom*.24+pore*.55)*(1.-.86*thin)*(.24+glint);
    c+=float3(.361,.282,.186)*plate*pow(saturate(salt+.31*glint-.107),6.);
    c*=lerp(float3(1.038,1.,.975),float3(1.83,1.18,1.19),thin);
}
if (abs(m-8.)<.3 && Sector.x>.5 && Coord0.x<.052) {
    float run=gn.noise(p*float3(.047,.083,.013)+.12*salt);
    float quartz=smoothstep(.14,1.83,Strata.x);
    float3 compact=lerp(float3(.009,.061,.098),float3(.24,.47,.57),quartz);
    float3 core=lerp(compact,c,.47)*clamp(Strata.x,.24,1.73);
    float snow=max(Strata.y,smoothstep(.355,.757,c.g)*(.62+.38*quartz));
    c=lerp(core,float3(.55,.67,.74)*(.71+.21*run+.38*quartz),snow);
    c*=.72+.32*smoothstep(1.04,9.62,p.z+run*2.53);
}
if(abs(m-7)<.3){
   c*=.59+.32*scratch+.29*salt+.19*grain;
   c*=1-.36*waterline;
}
if (m>13.5 && m<14.5) {
   float tide=1.-smoothstep(2.08,3.77,p.z+scratch*.81+grain*.48);
   float slime=smoothstep(.46,.77,scratch*.83+.17*grain);
   float wash=1.-.49*slime-.26*salt;
   float seams=pow(gn.noise(p*float3(1.4,1.4,.081)),4.);
   float rust=smoothstep(.58,.78,scratch+.13*seams);
   c=lerp(c,c*float3(.58,.35,.16),rust*.63);
   c=lerp(c,float3(.012,.017,.018)*(.64+.56*salt)+float3(.042,.032,.017)*pow(grain,4.),tide);
   c*=wash+.31*grain;
}
if (m>10.5 && m<11.5) {
   // A rock face keeps its authored mineral tint even in shade. The
   // substrate shows through thin snow at the edge of the accumulation.
   float fracture=saturate((Strata.x-.14)*.93);
   float3 bed=max(c,float3(.014,.017,.019));
   float3 cold=lerp(float3(.023,.033,.042),float3(.143,.154,.151),saturate(c.g*1.821));
   float stained=gn.noise(p*float3(.041,.059,.009));
   cold*=lerp(float3(.83,.931,1.05),float3(1.26,1.082,.905),smoothstep(.31,.73,stained));
   float3 material=lerp(bed,cold,.43*Sector.x);
   float relic=Sector.x*smoothstep(.197,.657,c.g);
   float sheet=saturate(max(Strata.y,relic*(.33+.51*fracture)));
   float3 settled=lerp(float3(.215,.272,.345),float3(.669,.717,.774),saturate(.38*Strata.x+.53*Strata.y));
   c=lerp(material*clamp(Strata.x,.167,1.992),settled,sheet);
   c*=lerp(.44,1.,smoothstep(.81,14.62,p.z+5.24*salt));
}
if (m>11.5 && m<13.5) {
   // Eroded bedding and wet salt darkening are anchored in island coordinates.
   float rock=gn.fbm(p.xy*.023+p.z*.003);
   float vein=gn.noise(p*float3(.14,.14,.033)+rock*.72);
   float joint=1.-smoothstep(.022,.12,abs(vein-.46));
   float shelf=gn.noise(p*float3(.023,.033,.17)+vein);
   float shade=.11+.39*rock+.49*vein+.52*shelf;
   float dark=lerp(.49,1.,smoothstep(1.,16.,p.z+7.*shelf));
   if(m>11.5) {
      float tree=gn.fbm(p.xy*.127+float2(vein,rock));
      c=lerp(c,float3(.012,.027,.034),smoothstep(.32,.7,tree)*.83);
      if(m>12.5)c=lerp(c,float3(.032,.038,.051),smoothstep(.28,.72,rock)*.7);
      shade*=.56+.42*tree;
   }
   c*=dark*shade*(1.-.44*joint);
}
c*=lerp(1.,.683+.119*salt,DampFilm.x);
c=lerp(c,float3(.256,.327,.397),DampFilm.y*.49);
float3 clay=lerp(float3(.133,.141,.144),float3(.55,.549,.537),saturate(dot(Tint.rgb,float3(.24,.68,.08))));
clay*=m>2.5 && m<3.5 ? .15:1;
return lerp(c,clay,TideA)*lerp(.32,1.,pow(Occl,.69));

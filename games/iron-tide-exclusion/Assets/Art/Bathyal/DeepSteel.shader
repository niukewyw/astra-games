Shader "Iron Tide/Immersion enamel"
{
    Properties
    {
        [NoScaleOffset] _Stock ("Surface registry",2D) = "white" {}
        [NoScaleOffset] _Wear ("Colour and corrosion",2D) = "gray" {}
        [NoScaleOffset] _Enamel ("Enamel relief",2D) = "white" {}
        [NoScaleOffset] _Traction ("Rolled tread",2D) = "white" {}
        [NoScaleOffset] _Footprint ("Contact",2D) = "black" {}
        [NoScaleOffset] _Film ("Sheet water",2D) = "white" {}
        [NoScaleOffset] _Sea ("Caustic patterns",2D) = "black" {}
        [NoScaleOffset] _Basin ("Irradiance",3D) = "black" {}
        _Patina ("Wear",Range(0,2)) = 1
        _Signal ("Signal colour",Color) = (1,1,1,0)
    }
    SubShader
    {
        Tags { "Queue"="Geometry" "RenderType"="Opaque" }
        LOD 300
        CGPROGRAM
        #pragma target 3.5
        #pragma surface surf Standard fullforwardshadows addshadow vertex:vert
        #include "UnityCG.cginc"
        #include "Immersion.cginc"
        sampler2D _Stock,_Wear,_Enamel,_Traction,_Footprint,_Film;
        half4 _Signal;
        half _Patina;
        struct Input
        {
            float4 tool;
            half4 pigment;
            half4 finish;
            half4 group;
            float3 worldPos;
            float3 worldNormal;
            INTERNAL_DATA
        };
        void vert(inout appdata_full v,out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input,o);
            float u=v.texcoord1.x;
            o.pigment=tex2Dlod(_Stock,float4(u,.125,0,0));
            o.finish=tex2Dlod(_Stock,float4(u,.375,0,0));
            o.group=tex2Dlod(_Stock,float4(u,.625,0,0));
            o.group.x=floor(64.*u);
            o.group.z*=saturate(v.texcoord2.y);
            o.tool=float4(v.texcoord.xy,v.texcoord1.y,v.texcoord2.x);
        }
        void surf(Input IN,inout SurfaceOutputStandard o)
        {
            float3 p=IN.worldPos;
            float2 uv=IN.tool.xy/1.76;
            half arc=saturate(IN.tool.w);
            half dust=saturate(IN.tool.z);
            // Slot IDs are authored per face in the finish channel.
            half slot=round(IN.group.x);
            half grip=1.-step(.5,abs(slot-23.));
            half yellow=1.-step(1.5,slot);
            half red=step(3.5,slot)*(1.-step(5.5,slot));
            half orange=1.-step(.5,abs(slot-6.));
            half stripe=1.-step(.5,abs(slot-2.));
            half crate=1.-step(.5,abs(slot-21.));
            half board=1.-step(.5,abs(slot-10.));
            half copper=IN.group.y;
            half floorMask=IN.group.z*(1.-smoothstep(.019,.311,abs(p.y)));
            half lamp=IN.finish.w;
            half handrail=1.-step(.5,abs(slot-3.));
            half brass=1.-step(.5,abs(slot-17.));
            half pipe=1.-step(.5,abs(slot-18.));
            half sheet=1.-step(.5,abs(slot-22.));
            // Studded nosings turn at the cross-joints before the drain.
            half land=step(p.z,-9.91)*step(-19.29,p.z)*step(abs(p.x),1.52);
            grip=lerp(grip,land*(sheet+grip),floorMask*step(abs(p.x),1.52));
            half4 wear=tex2D(_Wear,uv);
            half4 age=tex2D(_Wear,uv*.381+float2(.173,.46));
            half4 relief=tex2D(_Enamel,uv);
            half4 tread=tex2D(_Traction,IN.tool.xy/1.638);
            half4 film=tex2D(_Film,p.xz/5.8);
            half puddle=saturate(film.a*.81+age.g*.543-.071);
            half3 bump=lerp(relief.xyz,tread.xyz,grip)*2.-1.;
            half gloss=IN.finish.x;
            bump.xy*=IN.finish.z*lerp(2.65,2.63,grip)*lerp(1.,.236,puddle*floorMask*(1.-grip*.82));
            o.Normal=normalize(half3(bump.xy,max(.363,bump.z)));
            float3 n=normalize(WorldNormalVector(IN,o.Normal));
            float3 v=normalize(_WorldSpaceCameraPos-p);
            half4 zone=LocalWeather(p,n);
            float2 foot=(p.xz+float2(22.,26.))/float2(44.,49.);
            half contact=tex2D(_Footprint,foot).r*floorMask;
            half ao=saturate(dust*lerp(.868,.211,floorMask)+contact*.967);
            half amount=IN.finish.y*_Patina*(1.-yellow*.223);
            half4 mortar=tex2D(_Wear,uv*.742+float2(.354,.131));
            half fracture=wear.r*.802+mortar.r*.321+wear.b*.812+age.r*.113;
            half loss=.818-.184*arc-.139*amount-.077*dust+.075*floorMask*(1.-stripe)-.092*stripe+.034*yellow;
            half chip=smoothstep(loss,loss+.067,fracture)*saturate(1.16*amount);
            half oxide=smoothstep(.697,.994,wear.a+.327*age.a)*saturate(.376+dust+wear.b)*amount;
            half scuff=saturate(wear.b*3.713-.13)*amount;
            half grain=.979+(.677*(wear.g-.5)+.354*(age.g-.5)+.173*(mortar.g-.5))*amount;
            half3 tint=IN.pigment.rgb*grain;
            tint*=lerp(1.,.018+2.01*tread.a,grip);
            tint*=lerp(half3(1.,1.,1.),half3(.977,.627,.042),yellow);
            tint*=lerp(half3(1.,1.,1.),half3(.864,.704,.451),stripe);
            tint*=lerp(half3(1.,1.,1.),half3(1.,.897,.648),orange);
            tint*=lerp(half3(1.,1.,1.),half3(.833,.756,.693),handrail);
            tint*=lerp(half3(1.,1.,1.),half3(.88,.741,.644),copper);
            half3 steel=lerp(half3(.088,.093,.101),half3(.624,.591,.571),wear.g);
            half3 rust=half3(.447,.219,.112)*(.591+.613*age.a);
            half3 stripped=lerp(steel,rust,saturate((.162+ao)*1.249+wear.a-.291));
            tint=lerp(tint,stripped,chip*.94);
            tint=lerp(tint,half3(.811,.713,.586),scuff*.615);
            tint*=lerp(half3(1.,1.,1.),half3(.997,.676,.552),oxide);
            tint*=1.+floorMask*(.447*(wear.g-.512)+.435*(age.g-.5));
            half strength=1.-saturate(ao*.967);
            half shadow=lerp(.344,1.,strength);
            half metallic=lerp(IN.pigment.w,.729,chip);
            half coating=saturate(grip+sheet);
            half wetSteel=floorMask*coating;
            half rear=smoothstep(22.86,24.44,-p.z);
            half duct=smoothstep(25.25,25.81,-p.z);
            half lightwell=smoothstep(3.89,6.31,p.y)*(1.-smoothstep(6.15,8.1,p.y));
            float3 gap=p-float3(.016,5.119+_BathyalStroke,10.36);
            half hull=yellow*(1.-smoothstep(18.73,24.1,dot(gap,gap)));
            half shade=lerp(.941,1.012,smoothstep(-2.39,1.81,gap.y));
            // The shell ages along the joints of its actual curved panels,
            // including the two top and bottom gores and the equatorial belt.
            if(hull>.05)
            {
                float bearing=atan2(abs(gap.x/4.357),abs(gap.z/4.245));
                float bend=asin(saturate(abs(gap.y)/4.074));
                float polar=abs(bend-.561)*4.074;
                float gore=abs(bearing-.218)*3.39;
                float joint=min(abs(bend-1.066)*4.07,min(polar,gore+step(bend,.562)));
                float seam=saturate(exp2(-joint*28.)*(.713+.641*age.r));
                float etch=saturate(.512+(wear.r-.364)*4.15+(.495-age.g)*3.54+1.685*seam);
                float fleck=smoothstep(.618,.711,age.r+.191*wear.r);
                float weather=smoothstep(.493,.776,age.a*.613+wear.r*.582+age.r*.576-.181);
                float erode=clamp(.949-.453*etch-.319*seam-.612*fleck,.19,1.04);
                tint*=lerp(1.,shade*(.639+.603*erode),hull);
                tint=lerp(tint,stripped*1.19,hull*saturate(seam*.827+fleck*.67+weather*.192));
                gloss-=saturate(hull*etch)*.084;
            }
            o.Albedo=tint*shadow*(1.-.56*wetSteel)*(1.-.93*duct)*(1.-hull*.05);
            o.Metallic=lerp(metallic,metallic*.686,ao)*(1.-wetSteel*.412);
            gloss+=.151*(relief.a-.5)+.072*arc-.183*chip-.123*oxide;
            gloss-=handrail*.087+grip*.048+abs(tread.r-.5)*grip*.079;
            o.Smoothness=saturate(gloss-.139*ao+floorMask*(puddle*.142-.074));
            o.Occlusion=lerp(.12,1.,strength)*(1.-wetSteel*.716);
            half rim=pow(1.-saturate(dot(v,n)),3.);
            half3 bounce=lerp(half3(.082,.149,.179),half3(.214,.146,.084),copper);
            half3 fill=tint*bounce*(.789+.512*zone.b+.56*copper);
            fill+=half3(.641,.481,.359)*(.055+.231*chip)*arc;
            fill+=half3(.035,.058,.073)*(.296+.704*zone.b)*rim;
            half shimmer=Conveyor(p);
            float3 dir=normalize(float3(-.715,.981,-.43));
            float u=-dot(gap,dir);
            float occlude=step(1.2,u)*(1.-smoothstep(15.,22.,dot(gap,gap)-u*u));
            half top=saturate(.377+.709*dot(n,dir));
            half wetLight=.981*top*saturate(zone.a*.893+zone.b*.36)*(1.-occlude);
            fill+=half3(.38,.73,.824)*shimmer*wetLight*(.122+.397*tint)*(1.-.62*wetSteel);
            // Light refracted through the south portion of the glazing
            // falls on the pressure wall even where it faces away from the sun.
            half lightNet=Conveyor(float3(.71*p.x,.653*p.z,.624*p.y));
            half upper=smoothstep(1.21,5.27,p.y);
            half curtain=upper*rear*(1.-duct)*(1.-.91*orange)*(1.-.796*copper)*lerp(.87,.21,metallic*metallic)*(.748+.32*wear.g);
            fill+=half3(.062,.184,.207)*curtain+half3(.817,1.551,1.714)*pow(lightNet,1.896)*curtain*(.128+.724*lightNet);
            // A narrower catchlight from the vertical reflector in the
            // service bay, with a softer wash from the roof above the watch desk.
            // A tall hot reflection on the round receivers and legible
            // specular break-up along the long copper service pipes.
            float3 bounceDir=reflect(-v,n);
            half side=exp2(-5.6*abs(bounceDir.x-.57));
            half rail=exp2(-6.71*abs(bounceDir.x+.713));
            half cylinder=exp2(-17.1*abs(bounceDir.x+.263));
            half lintel=exp2(-12.7*abs(bounceDir.y-.451));
            half3 whiteRim=half3(.731,.881,1.)*(.73+.683*wear.g);
            half polished=saturate(copper*.566+.52*arc+.609*rear*metallic);
            half strip=saturate(.024+.39*side+.244*rail+.266*lintel+.122*rim);
            fill+=polished*strip*(1.-.432*rear)*lerp(whiteRim,half3(1.,.526,.271),copper*.896)*(1.-.88*floorMask);
            half shine=exp2(-24.26*abs(bounceDir.x+.69));
            fill+=rear*copper*half3(.937,.751,.491)*pow(shine,1.4)*(.191+wear.g);
            fill+=copper*pow(cylinder,1.8)*half3(1.13,.819,.501)*(.271+wear.g);
            fill+=copper*half3(.755,.682,.613)*pow(rail,3.86)*(.212+.721*wear.g);
            fill+=brass*half3(.173,.163,.074)*(1.-.31*ao);
            fill+=handrail*half3(.433,.243,.024)*(.652+arc*.417);
            fill+=step(p.x,-11.)*step(-15.92,p.x)*step(4.516,p.y)*step(p.y,6.881)*step(4.85,p.z)*step(p.z,15.257)
                *half3(.223,.127,.022)*(.563+.776*zone.r)*(.24+.76*metallic);
            fill+=tint*crate*half3(.565,.372,.191);
            fill+=tint*(1.-chip*.74)*red*half3(.421,.162,.037);
            fill+=half3(.202,.151,.086)*red*exp2(-18.*abs(bounceDir.x+.174))*(.652+wear.g);
            half rightRamp=step(9.,p.x)*step(p.x,13.74)*step(.38,p.z)*step(p.z,5.14)*step(p.y,1.04)*grip;
            fill+=rightRamp*half3(.244,.209,.162)*(.459+.817*tread.a);
            fill+=red*rail*lightwell*whiteRim*.498;
            fill+=red*pow(rail,.711)*half3(.113,.115,.063)*step(1.73,p.y)*(1.-rear);
            half returnLight=saturate(.563+.755*dot(n,normalize(float3(-.487,.667,-.468))));
            fill+=hull*half3(.082,.029,.0)*(.34+.596*returnLight)*(1.-.724*chip);
            fill+=hull*(.374*arc+pow(saturate(dot(bounceDir,normalize(float3(-.676,.695,-.273)))),66.))*whiteRim*.48;
            fill+=tint*orange*half3(.549,.517,.146);
            fill+=half3(.173,.152,.081)*brass*rear;
            fill+=half3(.042,.048,.048)*zone.b*(.366+rim*.783)*(1.-hull*.67);
            // Short amber and green return light from the installed emitters.
            half3 warm=half3(.967,.461,.136);
            half3 cold=half3(.143,.716,.817);
            half3 light=warm*min(1.272,zone.r)+cold*min(1.52,zone.g);
            fill+=light*(.141+.354*tint)*(1.-.43*rear);
            fill+=.111*float3(1.07,.73,.31)*board*lightwell;
            // Amber pools on the pressure wall directly around the four
            // caged fittings. Reflect the actual stamped spacing.
            float2 wallLamp=abs(p.xy)-float2(1.56,4.82);
            float2 dockLamp=abs(p.xy)-float2(7.19,2.05);
            float eta=min(dot(wallLamp,wallLamp),dot(dockLamp,dockLamp));
            fill+=rear*(1.-duct)*exp2(-3.09*eta)*half3(.519,.238,.046)*(1.-copper*.814);
            fill*=1.-.403*step(1.,lamp);
            half3 dd=half3(abs(gap.x)-2.696,gap.y+.211,gap.z+3.722);
            fill+=warm*exp2(-2.46*dot(dd,dd))*(.331+.134*tint);
            half3 lampTint=lerp(tint,half3(1.,.542,.234),step(2.26,lamp)*step(.423,tint.r)*step(tint.b,.814));
            half3 glow=lampTint*lamp;
            glow=lerp(glow,_Signal.rgb*_Signal.a,step(.001,_Signal.a));
            glow*=lerp(1.,.733,step(1.,lamp)*step(.533,ao));
            glow*=lerp(half3(1.,1.,1.),half3(.953,.801,.574),step(29.,slot)*step(slot,31.3));
            glow*=1.-.131*step(30.6,slot)*step(slot,31.3);
            half3 falloff=half3(.72,.347,.094);
            fill+=falloff*exp2(-.442*dot(dd,dd))*(.182+.117*tint);
            o.Emission=(fill*shadow+glow)*(1.-.312*ao);
            half enamel=saturate(hull*(.476+.67*top));
            o.Emission*=lerp(half3(1.,1.,1.),half3(1.031,.973,.626),enamel);
            o.Emission+=half3(.22,.112,.023)*(1.-pow(saturate(1.-arc),2.))*rear*metallic;
            o.Emission+=half3(.236,.149,.044)*handrail*rear;
            if(duct>.001)
            {
                half3 path=half3(.022,.079,.096)*(.68+.627*wear.g)+half3(.017,.156,.169)*zone.g;
                half low=1.-smoothstep(2.113,2.482,p.y);
                o.Emission=lerp(o.Emission,path+glow*lerp(.963,.412,low)*half3(.433,.994,1.084),duct);
                o.Smoothness*=1.-.29*duct;
            }
            if(floorMask>.11 && n.y>.463)
            {
                half patina=saturate(.489+.745*(mortar.g-.47)+.894*(wear.g-.49)+.232*age.g);
                half3 base=half3(.219,.215,.199)*(.743+patina*.391)*(1.-.58*ao);
                base+=half3(.049,.042,.032)*sternFloor(p,v);
                base+=half3(.41,.613,.683)*(shimmer*.114+grip*(.96*(tread.a-.51)+.559*(tread.g-.5)));
                base+=.031*grip;
                half3 mirror=FloorReturn(p,v,n,film,mortar.g,puddle,wear.g);
                o.Emission=lerp(o.Emission,base,wetSteel*.882);
                o.Emission+=stripe*half3(.093,.044,.0);
                o.Emission+=mirror*floorMask*(.152+.867*coating)*(1.-.837*ao)*(1.-grip*.441);
            }
            if(IN.group.w>.5)
            {
                o.Emission=PortReturn(p,v,n)*half3(.761,.94,.959);
                o.Albedo*=.117;
                o.Metallic=.136;
                o.Occlusion=.089;
                o.Smoothness=.951;
            }
            o.Alpha=1.;
        }
        ENDCG
    }
    Fallback "Standard"
}

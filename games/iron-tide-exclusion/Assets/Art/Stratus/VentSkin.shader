Shader "Iron Tide/Stratus industrial paint"
{
    Properties
    {
        [NoScaleOffset] _Stock ("Coating registers",2D) = "white" {}
        [NoScaleOffset] _Wear ("Frost, pigment, scuffs, salt",2D) = "gray" {}
        [NoScaleOffset] _Enamel ("Metal slope and gloss",2D) = "white" {}
        [NoScaleOffset] _Traction ("Tread profile",2D) = "white" {}
        [NoScaleOffset] _Footprint ("Continuous deck contact",2D) = "black" {}
        _Soot ("Contact", Range(0,1)) = .87
        _WearRate ("Edge exposure", Range(0,2)) = 1.
        _Bounce ("Cloud bounce", Range(0,1)) = .13
        _Flux ("Ring signal", Range(0,2)) = 0
        _Sink ("Discharge cycle", Range(0,1)) = 0
    }
    SubShader
    {
        Tags { "Queue"="Geometry" "RenderType"="Opaque" }
        LOD 300
        CGPROGRAM
        #pragma target 3.5
        #pragma surface surf Standard fullforwardshadows addshadow vertex:vert
        #include "UnityCG.cginc"
        sampler2D _Stock, _Wear, _Enamel, _Traction, _Footprint;
        half _Soot, _WearRate, _Bounce, _Flux, _Sink;
        struct Input
        {
            float4 tool;
            half4 pigment;
            half4 finish;
            half4 group;
            float3 worldPos;
        };
        void vert(inout appdata_full v,out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input,o);
            float u=v.texcoord1.x;
            o.pigment=tex2Dlod(_Stock,float4(u,.125,0,0));
            o.finish=tex2Dlod(_Stock,float4(u,.375,0,0));
            o.group=tex2Dlod(_Stock,float4(u,.625,0,0));
            o.group.z*=saturate(v.texcoord2.y);
            o.tool=float4(v.texcoord.xy,v.texcoord1.y,v.texcoord2.x);
        }
        void surf(Input IN,inout SurfaceOutputStandard o)
        {
            float3 p=IN.worldPos;
            float2 uv=IN.tool.xy/1.76;
            half arc=saturate(IN.tool.w);
            half dust=saturate(IN.tool.z);
            half grit=IN.group.x;
            half copper=IN.group.y;
            half floorMask=IN.group.z*saturate(1.-abs(p.y)*8.);
            half lamp=IN.finish.w;
            half4 wear=tex2D(_Wear,uv);
            half4 age=tex2D(_Wear,uv*.381+float2(.443,.521));
            half4 relief=tex2D(_Enamel,uv);
            half4 tread=tex2D(_Traction,IN.tool.xy/.968);
            half3 normal=lerp(relief.xyz,tread.xyz,grit)*2.-1.;
            // Reduce sub-pixel specular variance at a grazing view. Mask
            // normal height at the optical seals before normalization.
            half gloss=IN.finish.x;
            half gain=IN.finish.z;
            normal.xy*=gain*lerp(2.31,1.42,grit);
            o.Normal=normalize(half3(normal.xy,max(.317,normal.z)));
            float2 footprint=(p.xz+float2(22.,25.))/44.;
            half contact=tex2D(_Footprint,footprint).r*floorMask;
            half ao=saturate(dust*lerp(.832,.251,floorMask)+contact*.88);
            // Uneven chipped paint follows tool radii and the two sizes of
            // flake. Linear data, so the neutral mean of a tile is 0.5.
            half amount=IN.finish.y*_WearRate;
            half fracture=wear.r*.852+age.r*.329+wear.b*.646;
            half loss=.871-.203*arc-.113*amount-.073*dust-.058*floorMask;
            half chip=smoothstep(loss,loss+.112,fracture)*saturate(1.271*amount);
            half salt=smoothstep(.597,.91,wear.a+.136*age.a)*saturate(dust+.35+wear.b)*amount;
            half scuff=saturate(wear.b*2.17-.112)*amount;
            half grain=lerp(.97,1.0,wear.r)+(.431*(wear.g-.5)+.31*(age.g-.5))*amount;
            // Heat-tinted deck alloy and paint share a thin, rough rolled coat.
            // Keep the white registration slashes distinct from the silicone tread.
            half plate=saturate((.821-IN.pigment.r)*4.)*floorMask;
            half3 tint=IN.pigment.rgb*lerp(half3(.934,.919,.907),half3(.868,.882,.913),floorMask);
            tint*=grain;
            tint*=lerp(1.,.167+1.618*tread.a,grit);
            half oxidized=smoothstep(.491,.79,.723*age.a+.159*wear.r+.212*wear.a);
            tint*=1.+floorMask*(.201*(wear.g-.512)+.772*(age.g-.5));
            tint=lerp(tint,tint*half3(1.141,.907,.807),oxidized*(.275+floorMask*.284));
            half3 metal=lerp(half3(.336,.311,.296),half3(.573,.544,.522),wear.g);
            half3 rust=half3(.64,.332,.136)*(.732+.52*age.a);
            half3 stripped=lerp(metal,rust,saturate((.298+ao)*1.153+wear.a-.514));
            tint=lerp(tint,stripped,chip*.847);
            tint=lerp(tint,half3(.712,.698,.674),scuff*.448);
            tint*=1.-.207*salt;
            // The galvanized face on each cross bar catches a low warm
            // reflection. Preserve the dark well between the actual bars.
            half bare=floorMask*saturate((IN.pigment.w-.595)*6.);
            tint+=half3(.234,.149,.086)*bare*lerp(.74,1.18,wear.g);
            // Exposed hatch lights sit behind laminated amber glass.
            half port=step(.39,lamp)*(1.-step(.45,lamp));
            half front=1.-smoothstep(.011,.062,abs(abs(p.x)-.729)-.089);
            float groove=abs(frac((p.y-.68*p.x+age.g*.033)*1.483)-.794);
            half film=1.-smoothstep(.015,.6,groove);
            tint=lerp(tint,tint*(.213+.213*age.a+.437*film),port);
            half glint=exp2(-groove*50.)*front*port*saturate((2.24-p.y)*3.2);
            half amber=saturate((lamp-1.92)*12.);
            tint*=lerp(half3(1.,1.,1.),half3(1.,.544,.291),amber);
            half3 enamel=tint;
            half strength=1.-saturate(_Soot*ao);
            half shadow=lerp(.437,1.,strength);
            half metallic=lerp(IN.pigment.w,.69,chip);
            o.Albedo=enamel*shadow;
            o.Metallic=lerp(metallic,metallic*.71,ao)*(1.-floorMask*.211);
            gloss+=.172*(relief.a-.5)+.083*arc-.236*chip-.11*salt;
            gloss-=grit*.068+abs(tread.r-.5)*grit*.092;
            o.Smoothness=saturate(gloss-.146*ao-.098*floorMask+.028*grit);
            o.Occlusion=lerp(.161,1.,strength);
            half3 bounce=lerp(half3(.861,.925,1.),half3(1.,.741,.526),copper);
            // Cold reflected light from the charge finishes well before
            // the pressure arch. The orange technical stripe stays unlit.
            float3 gap=p-float3(0.,3.95,4.);
            half spill=exp2(-.267*dot(gap,gap))*(.169+_Flux*.302);
            half3 edge=half3(.713,.547,.432)*(.048+.289*chip)*arc;
            half3 fill=tint*bounce*(_Bounce+.148*copper-.093*floorMask)+edge;
            fill+=half3(.12,.829,1.)*spill*(.323+.677*tint);
            fill+=half3(.038,.057,.066)*floorMask*saturate(.884+.172*age.g-.521*ao);
            half3 emission=tint*lamp+glint*half3(.867,.438,.106);
            float3 daylight=half3(1.,.621,.345);
            // Low horizon reflection on the east-facing service teeth.
            fill+=daylight*tint*(.083+.12*copper)*saturate(.62+age.a-.713*ao)*(1.-floorMask);
            fill+=daylight*floorMask*.039*plate;
            half skyScrape=pow(saturate(1.-tint.r),2.)*saturate(.68+age.a);
            fill+=half3(.023,.031,.059)*(1.-floorMask)*(.625-.308*ao);
            // Lamp spill is attached to the housing and to the deck lamps.
            // Distances are in metres so it also reads at the side of the bay.
            if(p.z < -20.)
            {
                float3 s=float3(abs(p.x),p.y,p.z+22.18);
                float3 t=s-float3(1.879,.093,.474);
                float3 a=float3(max(0.,s.x-.527),s.y-3.501,s.z-.399);
                float3 h=s-float3(.664*clamp(round(s.x/.664),0.,2.),3.211,-.086);
                float3 k=s-float3(.729,1.871,-.381);
                fill+=half3(.069,.396,.404)*exp2(-dot(a,a)*77.)+
                      half3(.535,.264,.082)*(exp2(-dot(t,t)*25.)+exp2(-dot(h,h)*39.)*.48)+
                      half3(.139,.063,.017)*exp2(-dot(k,k)*4.);
                fill+=half3(.061,.029,.009)*saturate(1.-s.x*.31)*skyScrape;
            }
            else
            {
                float z=abs(p.z+11.07);
                z=min(z,min(abs(p.z+4.476),min(abs(p.z+1.281),abs(p.z+15.734))));
                float3 t=float3(abs(p.x)-2.032,p.y-.017,max(z-.161,0.));
                fill+=half3(.542,.338,.142)*exp2(-dot(t,t)*70.);
            }
            emission=lerp(emission,lerp(emission*(1.+_Flux),half3(.849,.211,.034),_Sink),IN.group.w);
            o.Emission=(fill*shadow+emission)*(1.-.348*ao);
            // Haze is limited to the five outlying relays. Keep the deck
            // unchanged even on quality tiers stripping built-in distance fog.
            float veil=smoothstep(54.,221.,distance(p,_WorldSpaceCameraPos))*.573;
            o.Emission=lerp(o.Emission,half3(.713,.741,.825),veil);
            o.Albedo*=1.-veil;
            o.Smoothness*=1.-veil;
            o.Alpha=1.;
        }
        ENDCG
    }
    Fallback "Standard"
}

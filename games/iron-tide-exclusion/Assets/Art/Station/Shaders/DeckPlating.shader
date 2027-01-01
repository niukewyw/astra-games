Shader "Iron Tide/Deck plating"
{
    Properties
    {
        _MainTex ("Rolled zinc", 2D) = "white" {}
        [NoScaleOffset] _BumpMap ("Mill and spangle relief", 2D) = "bump" {}
        [NoScaleOffset] _MetallicGlossMap ("Metal, paint loss, roughness, smoothness", 2D) = "gray" {}
        [NoScaleOffset] _Operations ("Stencil, service line, rubber, oil", 2D) = "black" {}
        _SheetOrigin ("Facility offset",Vector)=(0,0,0,0)
        _SiteScale ("Metres to service sheet", Float) = 0
        _Color ("Alloy", Color) = (.422,.424,.427,1)
        _Trim ("Oxide safety paint", Color) = (.77,.448,.165,1)
        _Pitch ("Panel width", Range(.7,4)) = 2
        _Lane ("Service marks", Range(0,1)) = 1
        _BaseSmoothness ("Base smoothness", Range(.25,.72)) = .515
        _GridOffset ("Grid offset", Vector) = (1,1,0,0)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        LOD 300
        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows addshadow vertex:vert
        #pragma target 3.5
        #pragma multi_compile_instancing
        #pragma shader_feature_local _ HELIOS_PRESS_REFLECTION
        sampler2D _MainTex, _BumpMap, _MetallicGlossMap, _Operations;
        float _SiteScale;
        fixed4 _Color, _Trim;
        float _Pitch, _Lane, _BaseSmoothness;
        float4 _GridOffset,_SheetOrigin;

        struct Input { float4 plate; float4 basis; };

        // A box has unrelated UV and tangent directions on its six faces. Project the
        // pressed profile into its tangent space so the screws stay round on the sides.
        void vert(inout appdata_full v, out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input, o);
            float3 w = mul(unity_ObjectToWorld,v.vertex).xyz;
            float3 n = UnityObjectToWorldNormal(v.normal);
            float3 t = UnityObjectToWorldDir(v.tangent.xyz);
            float3 b = cross(n,t) * (v.tangent.w * unity_WorldTransformParams.w);
            float3 u = abs(n.x) > .69 ? float3(0,0,1) : float3(1,0,0);
            float3 f = abs(n.y) > .69 ? float3(0,0,1) : float3(0,1,0);
            float ramp = n.y > .69 && n.y < .998 ? (abs(n.x)>abs(n.z) ? 1.0 : -1.0) : 0;
            o.plate = float4(dot(w,u),dot(w,f),step(.998,n.y),ramp);
            o.basis = float4(dot(u,t),dot(f,t),dot(u,b),dot(f,b));
        }
        float ink(float s, float width, float fw)
        {
            return 1 - smoothstep(width-fw,width+fw,abs(s));
        }
        void surf(Input IN, inout SurfaceOutputStandard o)
        {
            float2 pos = IN.plate.xy;
            float2 p = (pos+_GridOffset.xy)/_Pitch;
            float2 id = floor(p);
            float2 local = (frac(p)-.5)*_Pitch;
            float2 side = _Pitch*.5-abs(local);
            float fw = max(.00068,.45*max(fwidth(pos.x),fwidth(pos.y)));
            float relief = saturate(1-fw*24);
            float shift = frac(dot(id,float2(.75487766,.56984029)));
            // Plates are cut from different portions of the coil. A change of registration
            // happens only in the gasket between plates. Keep both mill axes parallel.
            float2 offset = frac(float2(dot(id,float2(.52393,.31011)),dot(id,float2(.2331,.87007))));
            float2 uv = pos*.48+offset;
            float3 zinc = tex2D(_MainTex,uv).rgb;
            float3 grain = UnpackNormal(tex2D(_BumpMap,uv));
            float4 alloy = tex2D(_MetallicGlossMap,uv);

            // Panel gap, 45 degree corner crop, bright rolled bevel and keeper groove.
            float chamfer = (side.x+side.y-.054)*.707107;
            float seam = min(min(side.x,side.y),chamfer);
            float panel = smoothstep(.006-fw,.006+fw,seam);
            float lip = ink(seam-.012,.005,fw)*relief;
            float groove = ink(seam-.034,.0015,fw)*relief;
            float2 outward = side.x<side.y ? float2(1,0) : float2(0,1);
            outward = chamfer<min(side.x,side.y) ? float2(.7071,.7071) : outward;
            float2 slope = sign(local)*outward*(lip*.49-groove*.12);

            // Countersunk cap screw and hex drive, narrow paired pry slots on service covers.
            float2 delta = side-.087;
            float bolt = length(delta);
            float hex = max(abs(delta.x),dot(abs(delta),float2(.5,.8660254)));
            float cap = ink(bolt,.017,fw)*relief;
            float screw = ink(hex,.0065,fw)*relief;
            float washer = ink(bolt-.019,.003,fw)*relief;
            float2 radial = -sign(local)*delta/max(.0001,bolt);
            slope += radial*(ink(bolt-.014,.003,fw)-washer*.7-ink(hex-.006,.002,fw))*.37*relief;
            float2 cutout = float2(side.x-.082,max(0,abs(local.y)-.057));
            float cut = length(cutout)-.011;
            float service = step(.78,shift);
            float slot = (1-smoothstep(-fw,fw,cut))*service*relief;
            slope.x += sign(local.x)*sign(cutout.x)*ink(cut,.004,fw)*service*.49*relief;

            // The raised treads run across the grade. Keep the adjacent flat plates clear.
            float2 along = IN.plate.w>0 ? float2(1,0) : float2(0,1);
            float ribAt = (frac(dot(pos,along)*8)-.5)*.125;
            float ribZone = abs(IN.plate.w)*smoothstep(.055,.085,seam)*relief;
            float rib = ink(ribAt,.017,fw)*ribZone;
            slope += along*sign(ribAt)*ink(abs(ribAt)-.016,.006,fw)*.44*ribZone;

            // A single intermittent painted walk line and the two edges of the shutter sill.
            float track = abs(pos.x)-4.7;
            float breaks = smoothstep(.026,.048,abs(frac(pos.y*.33333)-.5));
            float walk = ink(track,.036,fw)*breaks;
            float tag = ink(track+.088,.031,fw)*ink(frac(pos.y*.33333),.035,fw*.33333);
            float hazard = ink(abs(pos.y-8.6)-.74,.104,fw)*step(abs(pos.x),3.48)
                         * step(.47,frac((pos.x+pos.y)*2.46));
            // Non-repeating wear is registered to the equipment on each floor. Coating
            // stops at the seam, while the rubber and oil can also settle in the grooves.
            float4 work = tex2D(_Operations,(pos-_SheetOrigin.xy)*_SiteScale+.5)*IN.plate.z*step(.001,_SiteScale);
            float tread = saturate(work.b*(.746+.41*alloy.g));
            float oil = saturate(work.a*(.57+zinc.r));
            float chalk = work.r*panel*saturate(1-cap-slot-groove-washer);
            float paint = saturate((walk+tag+hazard)*_Lane+work.g)*IN.plate.z*panel;
            paint *= (1-smoothstep(.493,.739,alloy.g))*saturate(1-cap-slot-groove-washer);
            float3 base = _Color.rgb*(.525+1.24*zinc)*lerp(.912,1.059,shift);
            base *= .935+.065*smoothstep(.012,.155,seam);
            base = lerp(base,_Trim.rgb*(.57+.95*zinc),paint*.91);
            base = lerp(base,float3(.69,.69,.64)*(.56+.955*zinc),chalk*.91);
            base *= (1-.64*tread)*(1-.39*oil);
            base *= lerp(.11,1,panel);
            base += (.057*lip+.037*cap+.028*rib).xxx;
            base *= 1-saturate(.27*groove+.75*washer+.9*screw+.82*slot);
            float2 normalXY = slope + grain.xy*(.92-.35*paint-.2*chalk-.38*oil);
            o.Normal = normalize(float3(dot(normalXY,IN.basis.xy),dot(normalXY,IN.basis.zw),grain.z));
            o.Albedo = base;
            o.Metallic = saturate(lerp(.19,alloy.r,panel)+.13*cap+.1*lip-.54*paint-.28*slot-.31*tread-.41*chalk-.09*oil);
            o.Smoothness = saturate(_BaseSmoothness+.94*(alloy.a-.518)+.080*(shift-.5)
                          +.116*lip+.052*cap+.062*rib-.14*paint-.25*slot-.17*washer
                          -.194*tread-.13*chalk+.379*oil);
            o.Occlusion = lerp(.29,1,panel)*(1-.54*slot-.4*washer-.32*screw);
            #if defined(HELIOS_PRESS_REFLECTION) && !defined(UNITY_PASS_FORWARDADD) && !defined(UNITY_PASS_META)
            // DeckSteel only. The room probe projects distant walls correctly,
            // but its large box cannot place the winding beside the observer.
            // Intersect the reflected ray with two finite copper bands and the
            // arm lamp, measured from the top of the slab at world Y = -.10.
            float apron = abs(pos.y+1.5);
            UNITY_BRANCH if (IN.plate.z>.5 && pos.x<-.676 && pos.x>-6.15 && apron<8.76)
            {
                float3 fromEye = float3(pos-_WorldSpaceCameraPos.xz,-.1-_WorldSpaceCameraPos.y);
                float3 ray = reflect(normalize(fromEye),normalize(float3(normalXY*.63,1)));
                float2 travel = ray.xy/max(.15,ray.z);
                float2 coil = pos+2.476*travel+float2(.535,1.5);
                coil.y = max(0,abs(abs(coil.y)-1.715)-.988);
                float2 hood = pos+3.996*travel+float2(1.61,2.44);
                float focus = .41+.73*o.Smoothness;
                // The two finite banks are brushed across the axis. A broader
                // transverse lobe leaves a soft return rather than a sharp stripe.
                coil *= float2(.592,.487)*focus;
                hood *= float2(.66,.52)*focus;
                half warm = saturate(1-dot(coil,coil));
                half white = saturate(1-dot(hood,hood));
                // Feather at the plinth, the opposite bank of the lane and
                // grazing angles. Never carry an image across a seam or tread.
                half reach = saturate((-pos.x-.676)*2.4)*saturate((pos.x+6.15)*.715)
                           * saturate((8.76-apron)*.653)*smoothstep(.15,.33,ray.z);
                half polish = panel*o.Occlusion*saturate(1-.81*paint-.7*chalk-.75*tread)
                            * saturate(o.Smoothness*1.21+.28*oil+.17*alloy.r);
                o.Emission += (warm*warm*half3(.244,.143,.068)+white*white*half3(.284,.196,.105))
                            * reach*polish;
            }
            #endif
        }
        ENDCG
    }
    FallBack "Standard"
}

Shader "Iron Tide/Return sight glass"
{
    Properties
    {
        [NoScaleOffset] _Flow("Refracted light, slopes and bubbles",2D)="gray"{}
        _Level("Liquid height above spindle datum",Float)=10.235
        _Inner("Glass inner radius",Float)=1.992
    }
    SubShader
    {
        // The sight glass is backed by an opaque pressure drum. Shade both
        // interfaces together and write depth once. No grab or transparent sort.
        Tags { "RenderType"="Opaque" "Queue"="Geometry+20" "DisableBatching"="True" }
        Pass
        {
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "UnityCG.cginc"
            sampler2D _Flow;
            float _Level, _Inner;
            struct Varyings
            {
                float4 clip:SV_POSITION;
                float4 tank:TEXCOORD0;
                float3 eye:TEXCOORD1;
                half3 normal:TEXCOORD2;
                UNITY_FOG_COORDS(3)
            };
            Varyings vert(appdata_base v)
            {
                Varyings o;
                o.clip=UnityObjectToClipPos(v.vertex);
                float3 world=mul(unity_ObjectToWorld,v.vertex).xyz;
                float3 tank=world-mul(unity_ObjectToWorld,float4(0,0,0,1)).xyz;
                // Put the optical seam under the first 22.5 degree saddle.
                float turn=frac((atan2(-tank.x,tank.z)-.39269908)*.15915494);
                o.tank=float4(tank,turn*6.85);
                o.eye=_WorldSpaceCameraPos-world;
                o.normal=UnityObjectToWorldNormal(v.normal);
                UNITY_TRANSFER_FOG(o,o.clip);
                return o;
            }
            fixed4 frag(Varyings i):SV_Target
            {
                float3 eye=normalize(i.eye);
                float3 n=normalize(i.normal);
                float3 transmitted=refract(-eye,n,.729927);
                float2 radial=i.tank.xz;
                // First hit on the machined inner drum after refraction through
                // the bent cover. A downward view reveals the top of the liquid.
                float a=max(dot(transmitted.xz,transmitted.xz),.0001);
                float b=dot(transmitted.xz,radial);
                float c=dot(radial,radial)-_Inner*_Inner;
                float travel=clamp((-b-sqrt(max(0,b*b-a*c)))/a,.0,.47);
                float innerHeight=i.tank.y+travel*transmitted.y;
                float slide=travel*dot(transmitted.xz,float2(-radial.y,radial.x))*.23;
                float2 uv=float2(i.tank.w+slide,innerHeight*.5);
                half4 flow=tex2D(_Flow,uv*float2(.55,.42));
                float2 slope=flow.gb-.5;
                half4 fine=tex2D(_Flow,uv*float2(1.33,1.49)+slope*.087);
                float h=_Level+.061*slope.x+.027*slope.y;
                float edge=i.tank.y-h, inner=innerHeight-h+.021*slope.y;
                float pixel=clamp(fwidth(edge),.003,.06);
                float lens=1-smoothstep(.002,.009+pixel*.77,abs(edge));
                float fill=1-smoothstep(-pixel,pixel,inner);
                float meniscus=1-smoothstep(.003,.012+pixel*.81,abs(inner));
                float interfaceBand=saturate(abs(fill-(1-smoothstep(-pixel,pixel,edge))));
                float glint=saturate(dot(n,eye));
                float fresnel=.04+.82*pow(1-glint,4);
                float rim=1-smoothstep(.42,.82,abs(i.tank.y-10.194));
                half3 cold=lerp(half3(.056,.141,.141),half3(.024,.156,.149),fill);
                cold+=half3(.062,.142,.129)*(flow.g*.6+flow.r*.45+fine.r*.35);
                cold+=half3(.36,.71,.659)*saturate((fine.a*.93+flow.a*.565)*(.33+.60*fill));
                cold*=.53+.47*rim;
                // The underside of the meniscus occludes the lit backing.
                cold*=.58+.42*smoothstep(.006,.029+pixel,abs(edge+.035));
                cold+=half3(.242,.597,.557)*(.46*lens+.326*meniscus+.206*interfaceBand);
                half3 reflected=reflect(-eye,n);
                reflected.y+=slope.y*.064;
                half4 probe=UNITY_SAMPLE_TEXCUBE_LOD(unity_SpecCube0,reflected,2.4);
                half3 room=DecodeHDR(probe,unity_SpecCube0_HDR);
                half highlight=pow(saturate(dot(reflected,normalize(float3(-.69,.45,-.56)))),36);
                half3 color=cold+room*(.182+fresnel*.61)+half3(.49,.75,.77)*(highlight*.69+fresnel*.42);
                fixed4 result=fixed4(color,1);
                UNITY_APPLY_FOG(i.fogCoord,result);
                return result;
            }
            ENDCG
        }
    }
    Fallback "Diffuse"
}

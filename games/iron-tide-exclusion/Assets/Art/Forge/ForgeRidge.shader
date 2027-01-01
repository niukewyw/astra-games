Shader "Iron Tide/Cleaved caldera"
{
    Properties
    {
        _Basalt ("Asteroid basalt", 2D) = "gray" {}
        _Fissures ("Fault and powder field",2D) = "gray" {}
        _LightDir ("Rock face towards sun",Vector) = (.361,.732,-.578,0)
    }
    SubShader
    {
        Tags { "Queue"="Geometry" "RenderType"="Opaque" }
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5
            #include "UnityCG.cginc"
            struct Coordinates { float4 pos:SV_POSITION; float3 location:TEXCOORD0; float3 coarse:TEXCOORD1; };
            Coordinates vert(appdata_base v)
            {
                Coordinates o;
                o.pos=UnityObjectToClipPos(v.vertex);
                o.location=mul(unity_ObjectToWorld,v.vertex).xyz;
                o.coarse=UnityObjectToWorldNormal(v.normal);
                return o;
            }
            sampler2D _Basalt, _Fissures;
            float4 _LightDir;
            half4 frag(Coordinates i):SV_Target
            {
                float3 p=i.location;
                float3 view=normalize(_WorldSpaceCameraPos.xyz-p);
                float3 n=normalize(cross(ddx(p),ddy(p)));
                n*=sign(dot(n,view));
                float3 slope=normalize(lerp(n,i.coarse,.164));
                float3 w=pow(abs(slope),4.);
                w/=max(.001,w.x+w.y+w.z);
                float3 q=p*float3(.217,.119,.209);
                q.xz+=p.y*float2(.074,-.026);
                half3 field=tex2D(_Fissures,q.xy).rgb*w.z+
                    tex2D(_Fissures,q.zy+.313).rgb*w.x+tex2D(_Fissures,q.xz).rgb*w.y;
                half3 bed=tex2D(_Basalt,q.xy*.533).rgb*w.z+
                    tex2D(_Basalt,q.zy*.533+.169).rgb*w.x+tex2D(_Basalt,q.xz*.533).rgb*w.y;
                half3 fleck=tex2D(_Fissures,p.xy*float2(.747,.476)+p.z*float2(.517,-.173)).rgb;
                float3 fracture=tex2D(_Fissures,p.xz*.055+p.y*float2(.016,-.073)).rgb;
                float chips=(field.g-.5)*.631+(fleck.b-.5)*.633+(fracture.g-.5)*.84;
                float cut=saturate(field.r*1.363+fracture.r*.81+fleck.r*.41);
                float dip=saturate(dot(slope,normalize(_LightDir.xyz)));
                float edge=pow(saturate(1.-dot(view,slope)),3);
                float ledge=saturate(slope.y+.76*chips);
                float ash=smoothstep(.24,.89,ledge);
                float face=.17+.24*dip+.88*ash+.33*edge+.36*chips;
                half3 basalt=(bed*.537+half3(.112,.126,.163))*max(.12,face);
                basalt*=1-cut*.764;
                basalt+=half3(.018,.033,.065)+half3(.042,.061,.109)*saturate((distance(_WorldSpaceCameraPos,p)-38.)/73.);
                basalt+=half3(.114,.133,.171)*ash*(.62+fleck.b)*(.8+.43*edge);
                return half4(basalt,1.);
            }
            ENDCG
        }
    }
}

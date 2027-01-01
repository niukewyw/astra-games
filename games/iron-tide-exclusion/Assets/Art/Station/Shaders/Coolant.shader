Shader "Iron Tide Exclusion/Circulation"
{
    Properties
    {
        _Deep("Depth",Color)=(.027,.105,.115,1)
        _Weather("Surface",Color)=(.094,.408,.38,1)
        _Copper("Shaft reflected light",Color)=(1,.44,.14,1)
        [NoScaleOffset] _Flow("Refracted light and wave slopes",2D)="gray"{}
    }
    SubShader
    {
        Tags {"RenderType"="Opaque" "Queue"="Geometry+40"}
        Pass
        {
            Cull Back
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #pragma multi_compile_fog
            #include "UnityCG.cginc"
            struct vertOut
            {
                float4 clip:SV_POSITION;
                float3 world:TEXCOORD0;
                UNITY_FOG_COORDS(1)
            };
            fixed4 _Deep,_Weather,_Copper;
            sampler2D _Flow;
            vertOut vert(appdata_base i)
            {
                vertOut o;
                o.clip=UnityObjectToClipPos(i.vertex);
                o.world=mul(unity_ObjectToWorld,i.vertex).xyz;
                UNITY_TRANSFER_FOG(o,o.clip);
                return o;
            }
            fixed4 frag(vertOut i):SV_Target
            {
                float2 p=i.world.xz;
                float t=_Time.y;
                float radius=length(p);
                float2 flow=p/max(radius,.02);
                float2 swirl=float2(-flow.y,flow.x);
                half3 detail=tex2D(_Flow,p*.263+swirl*.053-t*float2(.015,.008)).rgb;
                half3 bend=tex2D(_Flow,p*.118+(detail.gb-.5)*.045+t*float2(.004,.0062)).rgb;
                float wave=sin(radius*12-t*1.63+bend.b*1.4);
                float ripple=detail.g;
                float wake=pow(saturate(1-abs(radius-3.06)*.76),2);
                float2 slope=flow*wave*(.012+.028*wake)+(detail.gb-.5)*.073+(bend.gb-.5)*.138;
                float3 normal=normalize(float3(slope.x,1,slope.y));
                float3 eye=normalize(_WorldSpaceCameraPos-i.world);
                float3 ray=reflect(-eye,normal);
                float fresnel=pow(1-saturate(dot(eye,normal)),3);
                // Analytic reflection of the main spindle, clipped by the water line
                // and by the elevation of the upper and lower copper windings.
                float a=max(.01,dot(ray.xz,ray.xz));
                float b=dot(p,ray.xz);
                float disc=b*b-a*(dot(p,p)-7.8);
                float along=(-b-sqrt(abs(disc)))/a;
                float h=along*ray.y;
                float casing=step(0,disc)*step(0,along)*step(h,12);
                float rung=(1-smoothstep(.22,.55,abs(h-3.26)))+(1-smoothstep(.32,.72,abs(h-8.03)));
                float3 color=lerp(_Deep.rgb,_Weather.rgb,.32+.22*ripple+.22*bend.g+.21*fresnel);
                color+=casing*(_Copper.rgb*rung*(.23+.42*ripple)+_Weather.rgb*.12);
                float caustic=(bend.r*1.17+detail.r*.29)*(.79+.46*detail.b);
                color+=float3(.119,.441,.399)*caustic;
                color+=float3(.25,.61,.57)*wake*smoothstep(.45,.91,ripple+.2*wave);
                float glint=pow(saturate(dot(ray,normalize(float3(-.24,.88,.33)))),146);
                color+=float3(.68,.91,1)*glint*.46;
                fixed4 result=fixed4(color,1);
                UNITY_APPLY_FOG(i.fogCoord,result);
                return result;
            }
            ENDCG
        }
    }
}

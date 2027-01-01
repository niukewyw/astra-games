Shader "Iron Tide/Cobalt capsule"
{
    Properties
    {
        [HideInInspector] _Reading ("Travel, lit lamps, ring and idle",Vector)=(0,4,0,1)
        [HideInInspector] _Ticker ("Unpaused seconds",Float)=0
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "DisableBatching"="True" }
        Pass
        {
            ZTest LEqual
            ZWrite Off
            Cull Back
            Blend One OneMinusSrcAlpha
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #pragma multi_compile_fog
            #include "UnityCG.cginc"
            float4 _Reading;
            float _Ticker;
            struct Varyings
            {
                float4 pos:SV_POSITION;
                float3 normal:TEXCOORD0;
                float3 light:TEXCOORD1;
                float2 pane:TEXCOORD2;
                UNITY_FOG_COORDS(3)
            };
            Varyings vert(appdata_full v)
            {
                Varyings o;
                o.pos=UnityObjectToClipPos(v.vertex);
                o.normal=UnityObjectToWorldNormal(v.normal);
                o.light=WorldSpaceViewDir(v.vertex);
                o.pane=float2((v.texcoord2.y-.5)*1254.-26.,v.texcoord1.y);
                UNITY_TRANSFER_FOG(o,o.pos);
                return o;
            }
            half4 frag(Varyings i):SV_Target
            {
                // Both walls are in the source. One transmission pass prevents
                // sorted faces on the rear wall from darkening the windings.
                clip(i.pane.y-.5);
                float3 normal=normalize(i.normal);
                float3 eye=normalize(lerp(i.light,UNITY_MATRIX_V[2].xyz,unity_OrthoParams.w));
                half grazing=1.-saturate(dot(normal,eye));
                half f=grazing*grazing;
                float z=abs(i.pane.x);
                half beat=_Reading.z;
                half gate=_Reading.w;
                half equator=exp2(-.036*z);
                half edge=smoothstep(142.,262.,z);
                half opacity=saturate(.047+.941*grazing+.228*edge+.054*equator);
                float3 r=reflect(-eye,normal);
                float3 shaft=mul((float3x3)UNITY_MATRIX_V,r);
                // Linear strip reflections, softened at grazing incidence.
                float band=shaft.x-shaft.y*.279;
                half box=exp2(-51.*abs(band+.507))+.55*exp2(-16.*abs(band-.526));
                half roll=box*saturate(.263+shaft.z)*(.091+.277*grazing);
                half3 tint=lerp(half3(.012,.038,.33),half3(.029,.191,.704),saturate(grazing+.37*f+equator));
                half3 glass=tint*opacity+roll*half3(.603,.848,1.);
                half interference=exp2(-.043*abs(z-(1.-beat)*206.-9.));
                half corona=gate*((.492+beat*.465)*equator+interference*.384*beat);
                glass+=half3(.017,.396,1.)*corona;
                half seal=exp2(-.083*abs(z-247.));
                glass+=gate*half3(.013,.113,.245)*seal;
                half4 color=half4(glass,opacity);
                UNITY_APPLY_FOG_COLOR(i.fogCoord,color,unity_FogColor*opacity);
                return color;
            }
            ENDCG
        }
    }
    Fallback Off
}
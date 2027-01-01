Shader "Iron Tide/Surge gauge"
{
    Properties
    {
        _Color("Lamp body",Color)=(.03,.41,.5,1)
        [HDR] _EmissionColor("Status",Color)=(.12,1.42,1.57,1)
        _ScaleOrigin("Meter origin",Vector)=(0,0,0,0)
        _ScalePitch("Meter pitch",Vector)=(0,0,0,0)
        _Pressure("Pressure",Range(0,1))=1
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows
        #pragma target 3.0
        struct Input{float3 worldPos;};
        half4 _Color,_EmissionColor;
        float4 _ScaleOrigin,_ScalePitch;
        float _Pressure;
        void surf(Input IN,inout SurfaceOutputStandard o)
        {
            // Only the nine recessed tick windows dim with pressure. The beacon stays visible.
            float3 delta=IN.worldPos-_ScaleOrigin.xyz;
            float segment=floor(dot(delta,_ScalePitch.xyz)+.5);
            half live=max(step(.42,delta.y),step(segment+.5,9*_Pressure));
            o.Albedo=lerp(half3(.01,.017,.022),_Color.rgb,live);
            o.Smoothness=.73;
            o.Metallic=.166;
            o.Emission=_EmissionColor.rgb*live;
        }
        ENDCG
    }
    FallBack "Standard"
}

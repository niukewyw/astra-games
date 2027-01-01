Shader "Iron Tide/Mare crane fittings"
{
    Properties
    {
        _MainTex("Rubber grain",2D)="white"{}
        [NoScaleOffset] _MetallicGlossMap("Metal and polished channels",2D)="black"{}
        [Normal] [NoScaleOffset] _BumpMap("Grain relief",2D)="bump"{}
        _BumpScale("Relief",Float)=.83
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows addshadow vertex:vert
        #pragma target 3.5
        #pragma multi_compile_instancing
        #include "UnityStandardUtils.cginc"
        sampler2D _MainTex,_MetallicGlossMap,_BumpMap;
        half _BumpScale;
        struct Input { float2 uv_MainTex; half4 lens; half2 joint; };
        void vert(inout appdata_full v,out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input,o);
            o.lens=v.color;
            o.joint=v.texcoord1.xy;
        }
        void surf(Input i,inout SurfaceOutputStandard o)
        {
            half4 grain=tex2D(_MetallicGlossMap,i.uv_MainTex);
            half3 seal=tex2D(_MainTex,i.uv_MainTex).rgb;
            // The three optical treatments have disjoint vertices. The remaining
            // white corners are the original rubber seats and protected conduits.
            half lamp=1-step(.21,i.lens.a);
            half pane=step(.21,i.lens.a)-step(.65,i.lens.a);
            half tag=step(.65,i.lens.a)-step(.9,i.lens.a);
            half gasket=step(.9,i.lens.a);
            half3 paint=half3(.606,.089,.039)*(.89+.68*seal.r);
            half3 enamel=lerp(paint,half3(.44,.432,.419),i.joint.y*.32*grain.g);
            o.Albedo=seal*gasket+enamel*tag+pane*half3(.049,.113,.173)+lamp*i.lens.rgb*.47;
            o.Metallic=grain.r*gasket+.05*tag+.28*pane+.05*lamp;
            o.Smoothness=grain.a*gasket+.397*tag+.862*pane+.53*lamp;
            o.Occlusion=1-.46*i.joint.x*(gasket+.43*tag);
            o.Normal=UnpackScaleNormal(tex2D(_BumpMap,i.uv_MainTex),_BumpScale*(gasket+.66*tag+.081*pane));
            o.Emission=lamp*i.lens.rgb*1.69+tag*paint*.19+pane*half3(.025,.054,.081);
            o.Alpha=1;
        }
        ENDCG
    }
    Fallback "Standard"
}

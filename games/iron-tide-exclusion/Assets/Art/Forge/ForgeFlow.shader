Shader "Iron Tide/Hot runner"
{
    Properties
    {
        [Toggle] _Pour ("Falling stream",Float) = 0
        _Rate ("Advection",Float) = 1
        _Heat ("Incandescence",Range(.1,3)) = 1
    }
    SubShader
    {
        Tags { "Queue"="Geometry" "RenderType"="Opaque" }
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #pragma target 3.0
            #include "UnityCG.cginc"
            struct Varying { float4 pos:SV_POSITION; float3 world:TEXCOORD0; UNITY_FOG_COORDS(1) };
            Varying vert(float4 pos:POSITION)
            {
                Varying o;
                o.pos=UnityObjectToClipPos(pos);
                o.world=mul(unity_ObjectToWorld,pos).xyz;
                UNITY_TRANSFER_FOG(o,o.pos);
                return o;
            }
            float _Rate,_Heat,_Pour;
            float hash(float2 p)
            {
                float3 q=frac(p.xyx*float3(.11631,.10713,.11269));
                q+=dot(q,q.yzx+28.51);
                return frac((q.x+q.y)*q.z);
            }
            float swash(float2 p)
            {
                float2 i=floor(p);
                float2 f=frac(p);
                f=f*f*(3-2*f);
                return lerp(lerp(hash(i),hash(i+float2(1,0)),f.x),
                    lerp(hash(i+float2(0,1)),hash(i+1),f.x),f.y);
            }
            half4 frag(Varying i):SV_Target
            {
                float t=fmod(_Time.y,1200.)*_Rate;
                float3 p=i.world;
                float2 a=lerp(float2(p.x,p.z+t*.784),float2(p.x+.188*p.z,p.y+t*3.32),_Pour);
                a*=lerp(float2(2.1,8.9),float2(34,1.618),_Pour);
                float n=swash(a*.47+float2(t*.417,0));
                float b=swash(a+float2(n*1.305,1.785*n));
                float c=swash(a*2.31+float2(b*3.64,1.916+n));
                float d=swash(a*5.71+float2(t*.113,n+b));
                float fizz=abs(c-.46)*.66+abs(n-.54)*.17+abs(d-.5)*.17;
                float seam=1-smoothstep(.004,.124,fizz);
                float wall=smoothstep(.437,.741,abs(p.x))*(1-_Pour);
                float hot=saturate(.299*n+.247*b+.17*d+.72*seam-wall*.491+_Pour*.386);
                // The arena ships in gamma space. Preserve orange detail in
                // the trough before the lens catches the white upper folds.
                half3 slag=half3(.611,.121,.022);
                half3 red=half3(1.06,.496,.061);
                half3 liquid=lerp(slag,red,smoothstep(.04,.49,hot));
                liquid=lerp(liquid,half3(1.379,.934,.277),smoothstep(.369,.724,hot));
                liquid=lerp(liquid,half3(1.819,1.393,1.192),smoothstep(.677,1.,hot));
                liquid*=lerp(.963,1.,_Pour);
                half4 color=half4(liquid*_Heat,1.);
                UNITY_APPLY_FOG(i.fogCoord,color);
                return color;
            }
            ENDCG
        }
    }
}

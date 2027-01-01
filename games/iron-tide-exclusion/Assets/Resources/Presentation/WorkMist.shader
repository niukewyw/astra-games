Shader "Hidden/Iron Tide/WorkMist"
{
    SubShader
    {
        Tags { "Queue"="Transparent-40" "RenderType"="Transparent" "DisableBatching"="True" "IgnoreProjector"="True" }
        Cull Front ZWrite Off ZTest Always
        Blend One OneMinusSrcAlpha
        ColorMask RGB
        Pass
        {
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex castVolume
            #pragma fragment scatter
            #include "UnityCG.cginc"
            UNITY_DECLARE_DEPTH_TEXTURE(_CameraDepthTexture);
            float4 _Profile;
            half4 _Tint;
            half _Strength;

            struct Varyings
            {
                float4 position:SV_POSITION;
                float4 screen:TEXCOORD0;
                float3 exitFace:TEXCOORD1;
                float3 origin:TEXCOORD2;
                float depth:TEXCOORD3;
            };
            Varyings castVolume(float4 vertex:POSITION)
            {
                Varyings o;
                o.position=UnityObjectToClipPos(vertex);
                o.screen=ComputeScreenPos(o.position);
                o.exitFace=vertex.xyz;
                o.origin=mul(unity_WorldToObject,float4(_WorldSpaceCameraPos,1)).xyz;
                o.depth=-UnityObjectToViewPos(vertex).z;
                return o;
            }

            half4 scatter(Varyings i):SV_Target
            {
                float depth=LinearEyeDepth(SAMPLE_DEPTH_TEXTURE_PROJ(_CameraDepthTexture,UNITY_PROJ_COORD(i.screen)));
                float3 path=i.exitFace-i.origin;
                float range=max(.001,length(path));
                float3 ray=path/range;
                float last=range*saturate(depth/max(.001,i.depth));
                // Clip the visible interval against a conservative sphere before integrating.
                float3 center=float3(0,0,_Profile.w*.66);
                float3 v=center-i.origin;
                float reach=_Profile.x+_Profile.w*_Profile.z;
                float r2=max(.45*_Profile.w*_Profile.w+_Profile.x*_Profile.x,
                    reach*reach+.12*_Profile.w*_Profile.w);
                float middle=dot(ray,v);
                float halfSpan=sqrt(max(0,r2-dot(v,v)+middle*middle));
                float first=max(.01,middle-halfSpan);
                float stepLength=max(0,last-first)*(1.0/14);
                if(stepLength<.0001)return 0;
                float jitter=frac(52.982*frac(dot(floor(i.position.xy),float2(.06711056,.00583715))));
                float3 p=i.origin+ray*(first+stepLength*lerp(.1,.9,jitter));
                half sum=0;
                [unroll] for(int k=0;k<14;k++)
                {
                    float z=max(p.z,0);
                    float2 uv=p.xy/(_Profile.xy+z*_Profile.z);
                    half taper=saturate(1-dot(uv,uv));
                    half falloff=(1-smoothstep(.36,1,z/_Profile.w))/(1+z*.77);
                    sum+=taper*taper*falloff*step(.001,p.z);
                    p+=ray*stepLength;
                }
                half density=saturate(sum*stepLength*_Strength*(.78+.55*saturate(-ray.z)));
                return half4(_Tint.rgb*density,density*.8);
            }
            ENDCG
        }
    }
    Fallback Off
}

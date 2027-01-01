Shader "Hidden/Iron Tide/InspectionLens"
{
    Properties { _MainTex ("Frame", 2D) = "white" {} }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        CGINCLUDE
        #include "UnityCG.cginc"
        sampler2D _MainTex,_Defocus;
        float4 _MainTex_TexelSize,_Lens;
        half _KeepField,_Guide;
        UNITY_DECLARE_DEPTH_TEXTURE(_CameraDepthTexture);

        float2 depthUV(float2 uv)
        {
            #if UNITY_UV_STARTS_AT_TOP
            if(_MainTex_TexelSize.y<0)uv.y=1-uv.y;
            #endif
            return uv;
        }
        float3 positionAt(float2 uv)
        {
            float z=LinearEyeDepth(SAMPLE_DEPTH_TEXTURE(_CameraDepthTexture,uv));
            return float3((2*uv-1)*_Lens.zw,1)*z;
        }
        half contact(float2 uv)
        {
            float2 texel=abs(_MainTex_TexelSize.xy);
            float3 p=positionAt(uv);
            float3 u=positionAt(uv+float2(0,texel.y))-p, d=p-positionAt(uv-float2(0,texel.y));
            float3 r=positionAt(uv+float2(texel.x,0))-p, l=p-positionAt(uv-float2(texel.x,0));
            float3 n=cross(abs(u.z)<abs(d.z)?u:d,abs(l.z)<abs(r.z)?l:r);
            n*=rsqrt(max(dot(n,n),1e-20));
            float2 radius=.026/max(.2,p.z)/_Lens.zw;
            float2 axis=float2(.999,.044);
            float occult=0;
            [unroll]for(int k=0;k<16;k++)
            {
                float t=(k+.62)*.0625;
                float3 v=positionAt(saturate(uv+axis*radius*(.054+t*t)))-p;
                float dist2=max(dot(v,v),1e-8);
                occult+=saturate((dot(n,v)-.00064)*rsqrt(dist2)-.063)*saturate(1-dist2*291);
                axis=float2(-.73737*axis.x-.67549*axis.y,.67549*axis.x-.73737*axis.y);
            }
            return 1-min(.64,occult*.126);
        }
        half4 focusPass(v2f_img i):SV_Target
        {
            float2 span=abs(_MainTex_TexelSize.xy)*_MainTex_TexelSize.w/900;
            float2 axis=float2(.259,.966);
            half3 color=0;
            [unroll]for(int k=0;k<25;k++)
            {
                color+=min(3,tex2D(_MainTex,i.uv+axis*sqrt((float)k)*1.51*span).rgb);
                axis=float2(-.73737*axis.x-.67549*axis.y,.67549*axis.x-.73737*axis.y);
            }
            return half4(color*.04,1);
        }
        half4 plate(float2 uv,half shade)
        {
            float2 pixel=depthUV(uv);
            float z=positionAt(pixel).z;
            half3 c=tex2D(_MainTex,uv).rgb;
            half3 bloom=tex2D(_Defocus,uv).rgb;
            // The circulating field has no opaque depth. A far plane sample
            // must never throw the field (or the star inside it) out of focus.
            half focus=smoothstep(.146,.57,abs(z-_Lens.x))*(1-_KeepField);
            half distant=smoothstep(.22,.55,z-_Lens.x)*_Lens.y*(1-_KeepField);
            half2 screen=(uv-half2(.595,.485))*2;
            half mask=1-.36*smoothstep(.15,1.72,dot(screen,screen));
            c=lerp(c*shade,bloom,max(focus*.84,distant*.97)*(1-_Guide));
            c+=.19*max(0,bloom-.52);
            c+=_KeepField*.38*max(0,bloom-.21)*saturate(2*(bloom.g-bloom.r));
            c*=mask*(1-.55*distant);
            #ifndef UNITY_COLORSPACE_GAMMA
            c=LinearToGammaSpace(max(c,0));
            #endif
            // A gentle toe for oil-blacked steel, and a longer shoulder for polished edges.
            c=max(0,(c-.27)*1.112+.27);
            half3 excess=max(0,c-.714);
            c=min(.714,c)+excess/(1+3.42*excess);
            half luma=dot(c,half3(.222,.702,.076));
            c=lerp(c,luma,.055);
            half grain=frac(52.982*frac(dot(floor(uv*_MainTex_TexelSize.zw),float2(.06711056,.00583715))));
            c+=half3(.011,.016,.02)*(1-luma)+.009*(grain-.5);
            #ifndef UNITY_COLORSPACE_GAMMA
            c=GammaToLinearSpace(max(c,0));
            #endif
            return half4(c,1);
        }
        half4 high(v2f_img i):SV_Target { return plate(i.uv,contact(depthUV(i.uv))); }
        half4 low(v2f_img i):SV_Target { return plate(i.uv,1); }
        ENDCG
        Pass
        {
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vert_img
            #pragma fragment focusPass
            ENDCG
        }
        Pass
        {
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vert_img
            #pragma fragment high
            ENDCG
        }
        Pass
        {
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vert_img
            #pragma fragment low
            ENDCG
        }
    }
}

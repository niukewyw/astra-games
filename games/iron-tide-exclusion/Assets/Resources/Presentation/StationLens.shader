Shader "Hidden/Iron Tide/StationLens"
{
    Properties { _MainTex ("Frame", 2D) = "white" {} }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        CGINCLUDE
        #include "UnityCG.cginc"
        sampler2D _MainTex, _Glow;
        float4 _MainTex_TexelSize;
        UNITY_DECLARE_DEPTH_TEXTURE(_CameraDepthTexture);
        float4 _Sensor, _Grade, _Step,_Chamber;
        float4x4 _CameraPose;
        half3 extract(float2 uv)
        {
            half3 c=tex2D(_MainTex,uv).rgb;
            half peak=max(c.r,max(c.g,c.b));
            return saturate(c)*smoothstep(.71,1.07,peak);
        }
        half4 extractPass(v2f_img i) : SV_Target
        {
            float2 d=abs(_MainTex_TexelSize.xy);
            half3 g=extract(i.uv-d)+extract(i.uv+d)+extract(i.uv+float2(d.x,-d.y))+extract(i.uv+float2(-d.x,d.y));
            return half4(.25*g,1);
        }
        half4 blurPass(v2f_img i) : SV_Target
        {
            float2 d=_Step.xy;
            half3 g=tex2D(_MainTex,i.uv).rgb*.227027;
            g+=.316216*(tex2D(_MainTex,i.uv+1.384615*d).rgb+tex2D(_MainTex,i.uv-1.384615*d).rgb);
            g+=.070270*(tex2D(_MainTex,i.uv+3.230769*d).rgb+tex2D(_MainTex,i.uv-3.230769*d).rgb);
            return half4(g,1);
        }
        float3 viewPoint(float2 uv)
        {
            float z=LinearEyeDepth(SAMPLE_DEPTH_TEXTURE(_CameraDepthTexture,uv));
            return float3((uv*2-1)*_Sensor.xy,1)*z;
        }
        // Estimate the local horizon in camera space. Use the shorter side at silhouettes.
        half occlusion(float2 uv)
        {
            float3 p=viewPoint(uv);
            float2 texel=1/_Sensor.zw;
            float3 l=p-viewPoint(uv-float2(texel.x,0)),r=viewPoint(uv+float2(texel.x,0))-p;
            float3 d=p-viewPoint(uv-float2(0,texel.y)),u=viewPoint(uv+float2(0,texel.y))-p;
            float3 n=cross(abs(u.z)<abs(d.z)?u:d,abs(r.z)<abs(l.z)?r:l);
            n*=rsqrt(max(dot(n,n),1e-20));
            float2 radius=min(.68/max(1,p.z),.145)*.5/_Sensor.xy;
            float2 offset=float2(.999,.045);
            float sum=0;
            [unroll] for (int k=0;k<12;k++)
            {
                float2 st=uv+offset*radius*(.085+.079*k);
                float3 delta=viewPoint(saturate(st))-p;
                float dist2=max(.00006,dot(delta,delta));
                float height=max(0,dot(n,delta)-.012);
                sum+=saturate(height*rsqrt(dist2)-.045)*saturate(1-dist2*1.88);
                offset=float2(-.73737*offset.x-.67549*offset.y,.67549*offset.x-.73737*offset.y);
            }
            return 1-min(.53,sum*.137)*saturate((35-p.z)*.066);
        }
        half4 finish(float2 uv,half visibility)
        {
            half3 color=tex2D(_MainTex,uv).rgb;
            half3 glow=tex2D(_Glow,uv).rgb;
            float2 screen=uv*2-1;
            half shade=1-_Grade.z*smoothstep(.18,1.75,dot(screen,screen));
            color*=visibility*_Grade.w;
            color=max(0,(color-.31)*_Grade.y+.31);
            color+=glow*_Grade.x;
            color*=shade;
            // A soft shoulder leaves texture in pale paint near broad emitters.
            half3 excess=max(0,color-.80);
            color=min(color,.80)+excess/(1+excess*3.15);
            return half4(color,1);
        }
        // Integrate along the visible part of a slightly tilted column of humid air.
        // The opaque depth bounds both the light and the brief induction pulse.
        float3 shaft(float2 depthUV)
        {
            float3 ray=mul((float3x3)_CameraPose,viewPoint(depthUV));
            float3 start=mul(_CameraPose,float4(0,0,0,1)).xyz;
            float2 lightSlope=float2(-.128,-.211);
            float2 a=start.xz+(start.y-12.0)*lightSlope;
            float2 b=ray.xz+ray.y*lightSlope;
            float speed=max(dot(b,b),.0001);
            float nearPoint=-dot(a,b)/speed;
            float2 tangent=a+b*nearPoint;
            float radius2=dot(tangent,tangent);
            float chord=sqrt(max(0,(33-radius2)/speed));
            float enter=saturate(nearPoint-chord),leave=saturate(nearPoint+chord);
            float extent=leave-enter;
            half3 rays=0;
            if(extent>0)
            {
                float3 sampleAt=start+ray*(enter+extent/12);
                float3 stride=ray*(extent/6);
                [unroll] for(int n=0;n<6;n++)
                {
                    float2 uv=sampleAt.xz+(sampleAt.y-12)*lightSlope;
                    float radius=length(uv);
                    float scatter=saturate((5.65-radius)*1.34)*smoothstep(.2,3.3,radius);
                    float window=smoothstep(1,11.5,sampleAt.y)*saturate((18-sampleAt.y)*.65);
                    float grille=.5+.5*sin(dot(uv,float2(3.69,-1.22))+.95*sin(uv.y*3));
                    grille=.16+1.47*grille*grille;
                    rays+=float3(.46,.775,.927)*window*scatter*grille;
                    sampleAt+=stride;
                }
                rays*=min(15,length(stride)*6)*.0058;
            }
            if(_Chamber.y<2.0)
            {
                float3 surface=start+ray-float3(0,_Chamber.z,0);
                float radius=length(surface);
                float sweep=abs(radius-2.3-_Chamber.y*6.7);
                float wave=saturate(1-sweep*.95);
                rays+=float3(.12,.89,.78)*wave*wave*saturate(1-_Chamber.y*.55)*.45;
            }
            return rays;
        }
        half4 composite(v2f_img i) : SV_Target
        {
            float2 depthUV=i.uv;
            #if UNITY_UV_STARTS_AT_TOP
                if(_MainTex_TexelSize.y<0) depthUV.y=1-depthUV.y;
            #endif
            half4 result=finish(i.uv,occlusion(depthUV));
            [branch] if(_Chamber.x>0) result.rgb+=shaft(depthUV)*(1-result.rgb);
            return result;
        }
        half4 simpleComposite(v2f_img i) : SV_Target { return finish(i.uv,1); }
        ENDCG
        Pass
        {
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vert_img
            #pragma fragment extractPass
            ENDCG
        }
        Pass
        {
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vert_img
            #pragma fragment blurPass
            ENDCG
        }
        Pass
        {
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vert_img
            #pragma fragment composite
            ENDCG
        }
        Pass
        {
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vert_img
            #pragma fragment simpleComposite
            ENDCG
        }
    }
    Fallback Off
}

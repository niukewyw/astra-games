Shader "Iron Tide/F17 Visor"
{
    Properties
    {
        _Color ("Smoked substrate", Color) = (.058,.056,.069,1)
        _Metallic ("Reflective film", Range(0,1)) = .368
        _Glossiness ("Smoothness", Range(0,1)) = .916
        [HideInInspector] _F17Studio ("Exhibit lighting", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        LOD 300
        CGPROGRAM
        #pragma surface surf F17Glass fullforwardshadows addshadow vertex:vert
        #pragma target 3.5
        #pragma multi_compile_instancing
        #include "UnityPBSLighting.cginc"

        half4 _Color;
        half _Metallic, _Glossiness, _F17Studio;
        struct Input { float3 worldPos; };

        void vert(inout appdata_full v)
        {
            // Only the turntable has a vertical helmet axis. Use its pivot
            // and the analytic derivative of suit.py's elliptical sections
            // to keep the reflected light box smooth across triangle fans.
            UNITY_BRANCH if (_F17Studio < .5h) return;
            float3 p = mul((float3x3)unity_ObjectToWorld, v.vertex.xyz);
            float3 across = UnityObjectToWorldDir(float3(1,0,0));
            float3 up = float3(0,1,0);
            float3 front = cross(across, up);
            front *= sign(dot(front, p));
            float h = (p.y - .008) / .074;
            float2 curve = float2(.00345,.01235);
            float2 radius = float2(.1088,.1329) + curve * (1 - h*h) - .0011*h;
            float2 slope = (-2*h*curve - .0011) / .074;
            float2 st = float2(dot(p,across), dot(p,front) - .018) / radius;
            float2 g = st / radius;
            float3 n = normalize(across*g.x + front*g.y - up*dot(st*g,slope));
            // Keep the normals on the eight-millimetre return and backing.
            if (dot(st,st) > .994 && dot(n,UnityObjectToWorldNormal(v.normal)) > .59)
                v.normal = normalize(mul(n, (float3x3)unity_ObjectToWorld));
        }

        void surf(Input d, inout SurfaceOutputStandard o)
        {
            o.Albedo = _Color.rgb;
            o.Metallic = _Metallic;
            o.Smoothness = _Glossiness;
            o.Occlusion = 1;
            o.Alpha = 1;
        }

        // A distant rectangular source in the reflection environment. Test
        // its four planes in homogeneous coordinates, including the back side.
        half panel(float2 ray, float facing, float2 extent, float softness)
        {
            float2 margin = extent * facing - abs(ray);
            float2 width = softness + .7 * fwidth(margin);
            float2 coverage = smoothstep(-width, width, margin);
            return coverage.x * coverage.y * step(0.0, facing);
        }

        half3 studioRadiance(float3 r)
        {
            // The light boxes have fixed world directions. The visor turns
            // underneath them and the same source moves over its convex skin.
            float keyFront = .54 * r.y - .841665 * r.z;
            float2 keyUV = float2(r.x, .841665 * r.y + .54 * r.z);
            half key = panel(keyUV, keyFront, float2(.85,.062), .015);

            float sideFront = .805 * abs(r.x) + .593275 * r.z;
            float2 sideUV = float2(.593275 * abs(r.x) - .805 * r.z, r.y - .033 * sideFront);
            half edge = panel(sideUV, sideFront, float2(.076,.056), .038);
            half bounce = panel(sideUV, sideFront, float2(.31,.19), .23);

            half3 room = lerp(half3(.151h,.141h,.142h), half3(.364h,.357h,.384h),
                              smoothstep(-.32,.59,r.y));
            // Warm bounce from the low work surface below the dark horizon.
            room += half3(.21h,.161h,.135h) * smoothstep(.015,.28,-r.y)
                  * (1 - smoothstep(.55,.70,-r.y));
            half3 radiance = room + half3(.96h,.98h,1.0h) * (key * 8.8h + edge * 3.38h + bounce * .66h);
            #ifndef UNITY_COLORSPACE_GAMMA
                radiance = GammaToLinearSpace(radiance);
            #endif
            return radiance;
        }

        inline void LightingF17Glass_GI(SurfaceOutputStandard s, UnityGIInput data, inout UnityGI gi)
        {
            #if defined(UNITY_PASS_FORWARDBASE)
                UNITY_BRANCH if (_F17Studio > .5h)
                {
                    // The isolated exhibit has no local probe. Supply its
                    // incoming specular light before Standard applies Fresnel.
                    gi = UnityGlobalIllumination(data, s.Occlusion, s.Normal);
                    float3 r = reflect(-normalize(data.worldViewDir), normalize(s.Normal));
                    gi.indirect.specular = studioRadiance(r);
                    return;
                }
            #endif
            LightingStandard_GI(s, data, gi);
        }

        inline half4 LightingF17Glass(SurfaceOutputStandard s, float3 viewDir, UnityGI gi)
        {
            return LightingStandard(s, viewDir, gi);
        }

        inline half4 LightingF17Glass_Deferred(SurfaceOutputStandard s, float3 viewDir, UnityGI gi,
            out half4 g0, out half4 g1, out half4 g2)
        {
            return LightingStandard_Deferred(s, viewDir, gi, g0, g1, g2);
        }
        ENDCG
    }
    Fallback "Standard"
}

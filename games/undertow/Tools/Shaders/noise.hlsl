struct TideNoise {
    float hash(float2 p) {
        float3 p3 = frac(p.xyx*float3(.1031,.1030,.0973));
        p3 += dot(p3,p3.yzx+33.33);
        return frac((p3.x+p3.y)*p3.z);
    }
    float n(float2 p) {
        float2 id=floor(p), f=frac(p);
        f=f*f*(3.-2.*f);
        return lerp(lerp(hash(id),hash(id+float2(1,0)),f.x),
                    lerp(hash(id+float2(0,1)),hash(id+1),f.x),f.y);
    }
    float noise(float3 p) {
        float3 i=floor(p),f=frac(p);
        float2 w=i.xy+float2(89,37)*i.z;
        return lerp(n(w+f.xy),n(w+float2(89,37)+f.xy),f.z*f.z*(3-2*f.z));
    }
    float fbm(float2 p) {
        float a=n(p);
        p=mul(float2x2(1.62,1.28,-1.28,1.62),p);
        return a*.55+n(p)*.29+n(mul(float2x2(1.35,1.7,-1.7,1.35),p))*.16;
    }
};
TideNoise gn;

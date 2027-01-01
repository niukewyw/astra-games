// The same 12 gravity waves and the exact displacement field also drive
// floating hulls, foot traffic, immersion tests and projectile impacts.
// Spectrum inserted by surface.py from the same constants as OceanState.cpp.
float2 sea=Coord0.xy;
float tm=Tide.x;
float4 humid=Texture2DSampleLevel(Basin,BasinSampler,sea*float2(BasinUV.z,BasinUVA)+BasinUV.xy,0);
float elev=humid.r;
float2 deriv=humid.gb;
float convergence=0.;
float4 squeezeX=0., squeezeY=0., squeezeZ=0., historyH=0.;
float orbital=0.;
//TIDE_SPECTRUM
float entrained=saturate(humid.a);

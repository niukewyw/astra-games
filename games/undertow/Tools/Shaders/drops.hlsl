// Gravity-driven rain on the outer windscreen. All drips stay behind the dash.
float2 uv=(Coord0-.5)*float2(1.19,1.06)+.5;
float border=pow(saturate(length((uv-.5)*float2(1.65,2.16))),2.);
float value=0.;
for(int layer=0;layer<2;layer++){
    float2 grid=uv*(layer==0?float2(246.,158.):float2(524.,367.));
    float drip=gn.hash(float2(floor(grid.x),3.));
    float times=Tide.x*(.03+drip*drip+24.*step(.933,drip));
    grid.y-=times;
    grid.x+=.093*sin(grid.y*.4+Tide.x*drip);
    float2 cell=floor(grid);
    float2 q=frac(grid)-float2(.21,.17)-.56*float2(gn.hash(cell+13.),gn.hash(cell));
    float mark=gn.hash(cell+1.19);
    float lens=length(q*float2(4.9,3.16));
    float drop=(1.-smoothstep(.68,1.,lens))*step(.71,mark);
    float fres=abs(q.y)*3.+.82*smoothstep(.48,1.,lens);
    float runnel=saturate(1.-abs(frac(grid.x)-.5)*18.)*step(.928,drip)*saturate(.94-uv.y);
    value+=drop*(.137+.43*fres)+.37*runnel;
}
return saturate((value+.025)*border)*lerp(.79,.26,saturate(Sector.x+Sector.y));

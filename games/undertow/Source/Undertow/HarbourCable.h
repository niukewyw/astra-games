#pragma once

#include "HarbourFX.h"

// Visual sweep on the live, metre-space chain. No forces or replacement
// collision curves. Arc length is measured back from the dart ferrule.
namespace TideRigging
{
    constexpr int32 Pieces=FSteelLine::Links;
    struct FSweep
    {
        FVector P[Pieces+1],Axis[Pieces+1],Side[Pieces+1];
        double Arc[Pieces+1]{};
        double Length=0.;
        explicit FSweep(const FSteelLine& Line,const FVector& Socket,double TipInset)
        {
            P[0]=Line.Exposed(0,Socket);
            for(int32 I=1;I<=Pieces;++I){
                P[I]=Line.Exposed(I,Socket);
                Arc[I]=Arc[I-1]+FVector::Distance(P[I-1],P[I]);
            }
            Length=Arc[Pieces]-(Line.Shoe.Set?0.:TipInset);
            const FVector Forward=(P[Pieces]-P[0]).GetSafeNormal(1.e-9,
                (Line.Hook-Socket).GetSafeNormal(1.e-9,FVector::ForwardVector));
            // Seed from the dart and parallel-transport towards the reel.
            // A world-up cross can flip the two lanes during a vertical haul.
            const FQuat Head=Line.HeadPose(Socket).GetRotation();
            FVector Last=Head.RotateVector(FVector::DownVector);
            FVector Across=Head.RotateVector(FVector::RightVector);
            for(int32 I=Pieces;I>=0;--I){
                const FVector A=I?(P[I]-P[I-1]).GetSafeNormal(1.e-12,Forward):Forward;
                const FVector B=I<Pieces?(P[I+1]-P[I]).GetSafeNormal(1.e-12,Forward):Forward;
                Axis[I]=I==0?B:I==Pieces?A:(A+B).GetSafeNormal(1.e-10,B);
                Across=FQuat::FindBetweenNormals(Last,Axis[I]).RotateVector(Across);
                Side[I]=(Across-Axis[I]*(Axis[I]|Across)).GetSafeNormal(1.e-10,FVector::RightVector);
                Last=Axis[I];
                Across=Side[I];
                if(I>0 && I<Pieces){
                    const double Turn=.5*(B-A).Size();
                    if(Turn>.001){
                        // A wire bend shorter than its own diameter must not
                        // reverse the inner wall. Taper only the tight knuckle.
                        const double Room=FMath::Min(Arc[I]-Arc[I-1],Arc[I+1]-Arc[I]);
                        const double Limit=.44*Room*FMath::Sqrt(FMath::Max(0.,1.-Turn*Turn))/Turn;
                        if(Limit<1.){
                            Corner[NumCorners]=Arc[I];
                            Radial[NumCorners++]=FMath::Max(.012,Limit);
                        }
                    }
                }
            }
        }
        double Corner[Pieces]{},Radial[Pieces]{};
        int32 NumCorners=0;
        double Fit(double Along,double Radius) const
        {
            double R=Radius;
            for(int32 I=0;I<NumCorners;++I)
                R=FMath::Min(R,Radial[I]+.20*FMath::Abs(Along-Corner[I]));
            return R/Radius;
        }
        FVector Locate(double Distance,int32& Segment,FVector& Tangent,FVector& U) const
        {
            const double Along=FMath::Clamp(Distance,0.,Length);
            while(Segment<Pieces && Arc[Segment]<Along)++Segment;
            while(Segment>1 && Arc[Segment-1]>Along)--Segment;
            const double T=FMath::Clamp((Along-Arc[Segment-1])/FMath::Max(1.e-7,Arc[Segment]-Arc[Segment-1]),0.,1.);
            Tangent=FMath::Lerp(Axis[Segment-1],Axis[Segment],T).GetSafeNormal(1.e-7,Axis[Segment]);
            const FVector Width=FMath::Lerp(Side[Segment-1],Side[Segment],T);
            U=(Width-Tangent*(Tangent|Width)).GetSafeNormal(1.e-7,Side[Segment]);
            return FMath::Lerp(P[Segment-1],P[Segment],T);
        }
    };
    inline void Skin(FProcMeshSection& M,FVector Point,FVector Face,FVector Along,FColor Color,
                     double Metal,double Rough,double Emit,double U,double V,double Rim)
    {
        auto& W=M.ProcVertexBuffer.AddDefaulted_GetRef();
        W.Position=Point*100.;
        W.Normal=Face;
        W.Tangent=FProcMeshTangent(Along,false);
        W.Color=Color;
        W.UV0=FVector2D(Metal,Rough);
        W.UV1=FVector2D(Emit,Emit>0.?3.:0.);
        W.UV2=FVector2D(U,V);
        W.UV3=FVector2D(0.,Rim);
        M.SectionLocalBox+=W.Position;
    }
    inline void Join(FProcMeshSection& M,uint32 Previous,uint32 Next,int32 Count)
    {
        for(int32 J=0;J<Count;++J){
            const uint32 A=Previous+J,B=Previous+(J+1)%Count;
            const uint32 C=Next+J,D=Next+(J+1)%Count;
            M.ProcIndexBuffer.Append({A,C,B,B,C,D});
        }
    }
    // Split long spans for shading and keep the actual contact vertices.
    // Adjacent rows then lie in the same swept collision capsule.
    struct FStations
    {
        static constexpr int32 MaxRows=224+Pieces+2;
        double At[MaxRows];
        int32 Count=1;
        FStations(const FSweep& S,double Begin,double End,double Spacing)
        {
            At[0]=Begin;
            const double Rate=FMath::Max(Spacing,(End-Begin)/208.);
            for(int32 I=1;I<=Pieces;++I){
                const double Here=I==Pieces?End:S.Arc[I];
                const double Start=At[Count-1];
                if(I<Pieces && (Here-Start<.012 || Here>End-.012))continue;
                const int32 Steps=FMath::Max(1,FMath::RoundToInt32((Here-Start)/Rate));
                for(int32 J=1;J<=Steps && Count<MaxRows;++J)At[Count++]=Start+(Here-Start)*J/Steps;
            }
        }
    };
    inline FColor Tint(FColor A,FColor B,double Weight)
    {
        return FColor(uint8(A.R+(double(B.R)-A.R)*Weight+.5),
                      uint8(A.G+(double(B.G)-A.G)*Weight+.5),
                      uint8(A.B+(double(B.B)-A.B)*Weight+.5));
    }
    // The two lanes are swaged into one oval coupling at each fitting.
    // Split the sleeve on its inner bridge. No co-axial or buried tubes.
    inline void Collar(FProcMeshSection& M,const FSweep& S,double Length,bool End)
    {
        constexpr double Spread=.205,Radius=.183;
        int32 Segment=1;
        const double Base=End?S.Length-Length:0.;
        const FStations Rows(S,Base,Base+Length,.235);
        for(int32 I=0;I<Rows.Count;++I){
            const double Along=Rows.At[I];
            const double Depth=End?S.Length-Along:Along;
            const double T=FMath::SmoothStep(0.,Length,Depth);
            const double Scale=S.Fit(Along,Spread+Radius);
            const double Offset=(.052+(Spread-.052)*T)*Scale;
            const double R=(.283+(Radius-.283)*T)*Scale;
            FVector Axis,U;
            const FVector Center=S.Locate(Along,Segment,Axis,U);
            const FVector V=Axis^U;
            const uint32 Row=M.ProcVertexBuffer.Num();
            for(int32 J=0;J<14;++J){
                const double A=UE_TWO_PI*(J<7?J+3:J+2)/12.;
                const FVector N=U*FMath::Cos(A)+V*FMath::Sin(A);
                Skin(M,Center+N*R+U*(J<7?-Offset:Offset),N,Axis,
                     Tint(FColor(78,86,92),FColor(158,115,64),1.-FMath::SmoothStep(.07,.32,FMath::Abs(T-.53))),
                     .71,.31,0.,S.Length-Along,A*R,.63);
            }
            if(I)Join(M,Row-14,Row,14);
        }
        const double Along=End?Base:Length;
        const double Scale=S.Fit(Along,Spread+Radius);
        FVector Axis,U;
        const FVector Center=S.Locate(Along,Segment,Axis,U);
        const FVector V=Axis^U;
        const uint32 Start=M.ProcVertexBuffer.Num();
        for(int32 J=0;J<=6;++J){
            const double A=UE_TWO_PI*J/12.;
            const FVector X=U*((Spread-Radius*FMath::Sin(A))*Scale);
            const FVector Y=Center+V*((Radius*FMath::Cos(A))*Scale);
            for(int32 Lane=0;Lane<2;++Lane){
                Skin(M,Y+(Lane?X:-X),End?-Axis:Axis,U,FColor(82,85,91),.63,.39,0.,Lane,J/6.,.49);
            }
            if(J){
                const uint32 A0=Start+2*J-2;
                if(End)M.ProcIndexBuffer.Append({A0,A0+2,A0+1,A0+1,A0+2,A0+3});
                else M.ProcIndexBuffer.Append({A0,A0+1,A0+2,A0+1,A0+3,A0+2});
            }
        }
    }
    inline void Lay(FProcMeshSection& M,const FSweep& S,double Load,bool Twin,int32 Quality)
    {
        const bool Split=Twin && S.Length>=1.95;
        const int32 Sides=Split?12:18;
        const double Joint=Split?FMath::Min(.87,.305*S.Length):0.;
        const FStations Rows(S,Joint,S.Length-Joint,Quality==0?.92:.55);
        const int32 Bundles=Split?2:1;
        M.ProcVertexBuffer.Reserve(Rows.Count*Sides*Bundles+210);
        M.ProcIndexBuffer.Reserve(Rows.Count*Sides*6*Bundles+1100);
        if(Split){Collar(M,S,Joint,false);Collar(M,S,Joint,true);}
        for(int32 Lane=0;Lane<Bundles;++Lane){
            int32 Segment=1;
            for(int32 I=0;I<Rows.Count;++I){
                const double Along=Rows.At[I],Out=S.Length-Along;
                FVector Axis,U;
                FVector Center=S.Locate(Along,Segment,Axis,U);
                const FVector V=Axis^U;
                const double Edge=FMath::Min(Along,Out)-Joint;
                const double Open=Split?FMath::SmoothStep(0.,2.34,Edge):1.;
                const double Spread=Split?.205+.205*Open:0.;
                const double Band=FMath::Abs(FMath::Fmod(Out+.24,8.48)-.405);
                const double Witness=Split?1.-FMath::SmoothStep(.26,.58,Band):0.;
                const double Tip=1.-FMath::SmoothStep(.55,1.15,FMath::Min(Along,Out-.38));
                const double Ferrule=Twin&&!Split?1.:FMath::Max(Witness,Tip);
                const double Radius=(Twin?(Split?.299:.294):.369)*(1.-.026*Load)*(1.+.086*Ferrule);
                const double Waist=Twin?1.:.72+.28*FMath::SmoothStep(.06,.87,Along);
                const double Base=(.183+(Radius-.183)*Open)*Waist;
                const double Ridges=.079*(1.-Ferrule)*Open;
                const double Scale=S.Fit(Along,Spread+Base*(1.+Ridges));
                Center+=U*((Lane?Spread:-Spread)*Scale);
                const uint32 Row=M.ProcVertexBuffer.Num();
                for(int32 J=0;J<Sides;++J){
                    const double Theta=UE_TWO_PI*J/Sides;
                    const double Helix=(Twin?4.:3.)*Theta+(Lane?-1.13:Twin?1.13:1.61)*Out;
                    const double Rib=FMath::Cos(Helix);
                    const FVector Radial=U*FMath::Cos(Theta)+V*FMath::Sin(Theta);
                    const FVector Cross=V*FMath::Cos(Theta)-U*FMath::Sin(Theta);
                    const FVector Face=(Radial+Cross*(4.05*Ridges*FMath::Sin(Helix))).GetSafeNormal();
                    const double R=Base*(1.+Ridges*Rib)*Scale;
                    const double Ridge=FMath::SmoothStep(-.38,.85,Rib);
                    const FColor Wire=Twin?Tint(FColor(63,73,78),FColor(130,137,141),Ridge):
                                          Tint(FColor(106,79,53),FColor(211,165,102),Ridge);
                    const FColor Casing=Tint(FColor(71,71,70),FColor(197,144,61),Witness);
                    Skin(M,Center+Radial*R,Face,Axis,Tint(Wire,Casing,Ferrule),.81-.33*Ferrule,
                         .337+.051*Rib,0.,Out,Theta*Base,.79*Ferrule+(.32+.14*Rib)*(1.-Ferrule));
                }
                if(I)Join(M,Row-Sides,Row,Sides);
            }
        }
    }
    // A fixed-pitch train indexed at the dart. Reeling never resizes the
    // whole chain. Only the reduced terminal segment passes the fairlead.
    inline void PulseChain(FProcMeshSection& M,const FSweep& S,double Phase,bool Live,int32 Quality)
    {
        constexpr double Pitch=1.78,Half=1.18,Width=.667,Radius=.184,Reach=Half+Radius;
        const int32 Links=FMath::Clamp(1+FMath::FloorToInt32((S.Length-2.*Reach-.79)/Pitch),0,142);
        const int32 Ring=Quality>0?14:10,Minor=Quality>0?6:5;
        const double Joint=Links?S.Length-(Links-1)*Pitch-2.*Reach:S.Length;
        const FStations Rows(S,0.,Joint,.31);
        M.ProcVertexBuffer.Reserve(Links*Ring*Minor+Rows.Count*12+13);
        M.ProcIndexBuffer.Reserve(Links*Ring*Minor*6+Rows.Count*72+36);
        int32 Segment=1;
        for(int32 I=0;I<Rows.Count;++I){
            const double Along=Rows.At[I];
            FVector Axis,B;
            const FVector Center=S.Locate(Along,Segment,Axis,B);
            const FVector V=Axis^B;
            const uint32 Row=M.ProcVertexBuffer.Num();
            const double End=FMath::SmoothStep(0.,.4,Joint-Along);
            const double R=(.296-.087*End)*S.Fit(Along,.296);
            for(int32 K=0;K<12;++K){
                const double A=UE_TWO_PI*K/12.;
                const FVector N=B*FMath::Cos(A)+V*FMath::Sin(A);
                Skin(M,Center+N*R,N,Axis,K%3?FColor(81,95,107):FColor(134,145,159),
                     .72,.32,0.,S.Length-Along,A*R,.46);
            }
            if(I)Join(M,Row-12,Row,12);
            if(I+1==Rows.Count && Links){
                const uint32 Tip=M.ProcVertexBuffer.Num();
                Skin(M,Center,Axis,B,FColor(92,105,118),.71,.33,0.,S.Length-Along,0.,.48);
                for(int32 K=0;K<12;++K)M.ProcIndexBuffer.Append({Tip,Row+(K+1)%12,Row+K});
            }
        }
        for(int32 Id=0;Id<Links;++Id){
            const double L=S.Length-Reach-Id*Pitch;
            const double Flash=Live?FMath::Exp(-FMath::Square((L/S.Length-Phase)*12.05)):0.;
            const uint32 Start=M.ProcVertexBuffer.Num();
            FVector Raceway[14],Plane[14],Basis[14];
            double Gauge[14];
            // Follow the bent link with a swept wire. Use a single tube plane
            // per section so the two sides of the bore never turn separately.
            for(int32 J=0;J<Ring;++J){
                const double T=UE_TWO_PI*J/Ring;
                const double Along=L+FMath::Cos(T)*Half;
                FVector Axis,B;
                const FVector Center=S.Locate(Along,Segment,Axis,B);
                const FVector U=(Id&1)?Axis^B:B;
                const double Scale=S.Fit(Along,Width+Radius);
                Raceway[J]=Center+U*(FMath::Sin(T)*Width*Scale);
                Plane[J]=U^Axis;
                Basis[J]=Axis;
                Gauge[J]=Scale*Radius;
            }
            for(int32 J=0;J<Ring;++J){
                const double T=UE_TWO_PI*J/Ring,X=FMath::Cos(T);
                const FVector A=Raceway[J]-Raceway[(J+Ring-1)%Ring];
                const FVector B=Raceway[(J+1)%Ring]-Raceway[J];
                const FVector In=A.GetSafeNormal(),Out=B.GetSafeNormal();
                FVector Spine=(In+Out).GetSafeNormal(1.e-10,Out);
                FVector Outward=(Plane[J]^Spine).GetSafeNormal(1.e-10,Basis[J]);
                const double Bend=FMath::Clamp(.5*(1.-(In|Out)),1.e-7,1.);
                const double R=FMath::Min(Gauge[J],FMath::Max(.003,
                    .48*FMath::Min(A.Size(),B.Size())*FMath::Sqrt((1.-Bend)/Bend)));
                const bool Tail=Id+1==Links && J==Ring/2;
                if(Tail || (Id==0 && J==0)){
                    // Seat the terminal crest exactly on the end face.
                    // Bending in the next station may not separate the joint.
                    FVector Axis,Guide;
                    const FVector Stop=S.Locate(Tail?Joint:S.Length,Segment,Axis,Guide);
                    Outward=Tail?-Axis:Axis;
                    Spine=((Id&1)?Axis^Guide:Guide)*(Tail?-1.:1.);
                    Raceway[J]=Stop-Outward*R;
                }
                const FVector Side=Spine^Outward;
                const bool Contact=FMath::Abs(X)<.53;
                const uint32 Row=M.ProcVertexBuffer.Num();
                for(int32 K=0;K<Minor;++K){
                    const double Angle=UE_TWO_PI*K/Minor;
                    const FVector N=Outward*FMath::Cos(Angle)+Side*FMath::Sin(Angle);
                    const FVector P=Raceway[J]+N*R;
                    const bool Cell=Contact && (K==0 || K==1 || K==Minor-1);
                    const FColor Tint0=Cell?FColor(72,175,218):Contact?FColor(79,88,103):FColor(135,147,162);
                    Skin(M,P,N,Spine,Tint0,Cell?.18:.76,Cell?.22:.29,Cell?.42+Flash*5.86:0.,
                         S.Length-L,T*.61,Contact?.21:.75);
                }
                if(J)Join(M,Row-Minor,Row,Minor);
            }
            Join(M,Start+(Ring-1)*Minor,Start,Minor);
        }
    }
}

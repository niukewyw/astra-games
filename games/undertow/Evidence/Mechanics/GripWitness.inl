// Gather witnesses directly on collision triangles. This file is included
// only by the standalone diagnostics, never by the gameplay solver.
#pragma once
namespace ClampStudy
{
    using namespace Carapace;
    using namespace Carapace::Pressure;
    constexpr double Hz=120.;
    struct Pin{
        int Link=-1,Face=-1;
        double Sq=1.e30;
        FVector Local=FVector::ZeroVector,Normal=FVector::ZeroVector;
        double Error()const{return std::sqrt(Sq);}
    };
    static double Limit(const FNode& N,FVector X){
        const FVector A=FVector(N.Lo)-X,B=X-FVector(N.Hi);
        const auto D=A.ComponentMax(B).ComponentMax(FVector::ZeroVector);
        return D.SizeSquared();
    }
    static void Search(Pin& Q,const FShell& Mesh,int Bone,FVector At){
        uint32 Stack[48]={0};int Pending=1;
        while(Pending){
            const auto Branch=Stack[--Pending];
            const auto& N=Mesh.Tree[Branch];
            if(Limit(N,At)>Q.Sq)continue;
            if(!N.Count){
                uint32 A=Branch+1,B=N.Right;
                if(Limit(Mesh.Tree[A],At)>Limit(Mesh.Tree[B],At))std::swap(A,B);
                Stack[Pending++]=B;Stack[Pending++]=A;continue;
            }
            for(uint32 I=N.Right;I<N.Right+N.Count;I++){
                const auto& T=Mesh.Faces[I];
                const FVector A(Mesh.Positions[T.A]),B(Mesh.Positions[T.B]),C(Mesh.Positions[T.C]);
                const auto Nrm=(B-A)^(C-A);
                if(Nrm.SizeSquared()<1.e-18)continue;
                const auto Point=FMath::ClosestPointOnTriangleToPoint(At,A,B,C);
                const auto Sq=(Point-At).SizeSquared();
                if(!(Sq<Q.Sq))continue;
                Q.Link=Bone;Q.Face=int(I);Q.Local=Point;Q.Sq=Sq;Q.Normal=Nrm.GetSafeNormal();
            }
        }
    }
    static bool IsPad(int Frame,int Id){
        const auto& Name=Armour[Frame]->Bones.Id[Id];
        return Name=="Talon"||Name=="KnuckleP"||Name=="CurlP"||Name=="ThumbP";
    }
    static Pin NearestHand(const FBody& Mech,FVector Point){
        Pin Best;
        for(int I=0;I<Mech.Count;I++){
            const auto& M=Mech.Member[I];
            if(IsPad(Mech.State->FrameId,M.Id))Search(Best,*M.Surface,M.Id,M.Pose.InverseTransformPosition(Point));
        }
        return Best;
    }
    static FVector Locate(const FBody& Actor,const Pin& P){
        for(int J=0;J<Actor.Count;J++)if(Actor.Member[J].Id==P.Link)return Actor.Member[J].Pose.TransformPosition(P.Local);
        return FVector(1.e5,0.,0.);
    }
    static void Mix(FBody& Out,const FBody& Old,const FBody& End,double Phase){
        Out.State=End.State;Out.Form=End.Form;Out.Count=0;
        int Slots[FAbyssBind::Capacity];std::fill_n(Slots,FAbyssBind::Capacity,-1);
        for(int J=0;J<Old.Count;J++)Slots[Old.Member[J].Id]=J;
        for(int I=0;I<End.Count;I++){
            const auto& M=End.Member[I];const int Index=Slots[M.Id];if(Index<0)continue;
            const auto& Last=Old.Member[Index].Pose;
            const auto T=FMath::Lerp(Last.GetLocation(),M.Pose.GetLocation(),Phase);
            const auto R=FQuat::Slerp(Last.GetRotation(),M.Pose.GetRotation(),Phase).GetNormalized();
            Out.Add(*M.Surface,FTransform(R,T),M.Id);
        }
    }
    // These are non-neighbours. Cuff-to-wrist, finger hinges, and hydraulic
    // fittings within the same assembly deliberately share a bearing surface.
    struct Clearance {
        int Counts[2]{},First=-1,When=-1,Which=-1,Checks=0;
        uint64 Arm=0,Rest=0;
        void Setup(int Frame){
            const auto& Bones=Armour[Frame]->Bones;
            for(auto Name:{"ToolP","Talon","KnuckleP","CurlP","ThumbP"}){
                int Id=Bones.Find(Name);
                if(Id>=0)Arm|=uint64(1)<<Id;
            }
            for(auto Name:{"HipP","LegP","FootP","HipS","LegS","FootS","Head","Hull","Pelvis","CapP","RotorP","VaneP","GimbalP",
                            "ArmS","ToolS","KnuckleS","ThumbS","CurlS","Press"}){
                int Id=Bones.Find(Name);
                if(Id>=0)Rest|=uint64(1)<<Id;
            }
        }
        void Test(const FBody& Driver,int Tick,int Quarter){
            if(!Arm)return;
            ++Checks;
            FBody A,B;FTouch Witness;
            for(int J=0;J<Driver.Count;++J){
                const auto& Part=Driver.Member[J];
                const auto Flag=uint64(1)<<Part.Id;
                if(Arm&Flag)A.Add(*Part.Surface,Part.Pose,Part.Id);
                if(Rest&Flag)B.Add(*Part.Surface,Part.Pose,Part.Id);
            }
            if(Intersects(A,B,FVector::ZeroVector,Witness)){
                ++Counts[Quarter!=0];
                if(First<0){First=Witness.First;Which=Witness.Second;When=Tick*4+Quarter;}
            }
        }
    };
}

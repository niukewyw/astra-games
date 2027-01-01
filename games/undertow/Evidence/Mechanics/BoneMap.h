// One small, in-memory bone graph for QA. All local transforms come from UTM3.
// The 3 display functions and FDuctDrive::Apply are read from the project at build time.
#pragma once
#include <map>
#include <numeric>
#include <sstream>
#include <iomanip>
struct FDiagnosticPart{
    FName Id;
    mutable FTransform Relative;
    FDiagnosticPart* Parent=nullptr;
    FVector Pivot,Bind;
    bool Visible=true;
    TArray<FVector3f> Vertices;
    TArray<uint32> Indices;
    void SetVisibility(bool Active){Visible=Active;}
    const FTransform& GetRelativeTransform()const{return Relative;}
};
struct FBoneSet{
    mutable std::map<FName,FDiagnosticPart> Parts;
    std::vector<FDiagnosticPart*> Order;
    mutable FTransform Root;
    FDiagnosticPart* Get(FName Id)const{
        auto It=Parts.find(Id);
        return It==Parts.end()?nullptr:&It->second;
    }
    FVector BindAt(FName Id)const{
        if(auto* Part=Get(Id))return Part->Bind;
        return FVector::ZeroVector;
    }
    FTransform World(FDiagnosticPart* Part)const{
        if(!Part)return Root;
        const auto P=World(Part->Parent);
        return FTransform((P.GetRotation()*Part->Relative.GetRotation()).GetNormalized(),P.TransformPosition(Part->Relative.GetLocation()));
    }
    void Pose(FName Id,FRotator R,FVector D=FVector::ZeroVector)const{
        if(auto* Part=Get(Id))Part->Relative=FTransform(R,Part->Bind+D);
    }
    void Place(FVector Pos,FRotator R)const{Root=FTransform(R,Pos);}
    void Apply(FName Id,const FTransform& WorldPose)const{
        if(auto* Part=Get(Id)){
            const FTransform Par=World(Part->Parent);
            Part->Relative=FTransform((Par.GetRotation().Inverse()*WorldPose.GetRotation()).GetNormalized(),Par.InverseTransformPosition(WorldPose.GetLocation()));
        }
    }
    FVector Point(FName Id,FVector Local=FVector::ZeroVector)const{return World(Get(Id)).TransformPosition(Local);}
    bool Load(const char* Name){
        FString Path=FString::Printf("Content/Payload/%s.utm",Name);
        TUniquePtr<FArchive> R(IFileManager::Get().CreateFileReader(*Path));if(!R)return false;
        uint32 Magic=0,N=0;(*R)<<Magic<<N;
        if(Magic!=0x334d5455||N>1000)return false;
        for(uint32 i=0;i<N;i++){
            char id[24]={},parent[24]={};FVector3f P;uint32 nv=0,nt=0;
            R->Serialize(id,24);R->Serialize(parent,24);R->Serialize(&P,12);(*R)<<nv<<nt;
            auto& Part=Parts[id];Order.push_back(&Part);
            Part.Id=id;Part.Parent=Get(parent);Part.Pivot=FVector(P);
            Part.Bind=Part.Parent?Part.Pivot-Part.Parent->Pivot:Part.Pivot;
            Part.Relative=FTransform(FQuat::Identity,Part.Bind);
            Part.Vertices.resize(nv);Part.Indices.resize(nt);
            for(auto& v:Part.Vertices){R->Serialize(&v,12);R->Seek(R->Tell()+36);}
            R->Serialize(Part.Indices.data(),nt*4);
        }
        return !R->IsError()&&R->Tell()==R->TotalSize();
    }
};

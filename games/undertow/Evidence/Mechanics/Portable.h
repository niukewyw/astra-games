// Minimal local C++ adapter for the pure dynamics sources. No game engine or
// rendering is linked. Results are geometric checks, not an Unreal build.
#pragma once
#ifndef FORCEINLINE
#if defined(_MSC_VER)
#define FORCEINLINE __forceinline
#else
#define FORCEINLINE inline
#endif
#endif
#include <algorithm>
#include <array>
#include <cmath>
#include <cassert>
#define checkSlow(e) assert(e)
#define check(e) assert(e)
#include <cstdint>
#include <cstdio>
#include <cstring>
#include <filesystem>
#include <fstream>
#include <memory>
#include <random>
#include <string>
#include <type_traits>
#include <utility>
#include <vector>
using uint64=uint64_t;using int32=int32_t;using uint8=uint8_t;using int64=int64_t;using uint32=uint32_t;
using TCHAR=char;using ANSICHAR=char;using FName=std::string;
#define TEXT(v) v
#define ANSI_TO_TCHAR(v) v
#define UE_LOG(owner,kind,fmt,...) std::printf(fmt "\n",__VA_ARGS__)
#define MoveTemp std::move
#define MakeUnique std::make_unique
#define Swap std::swap
template<class T> using TUniquePtr=std::unique_ptr<T>;
template<class T>struct TArray:std::vector<T> {
    int32 Num()const{return (int32)this->size();}
    T& Last(){return this->back();}
    const T& Last()const{return this->back();}
    bool IsEmpty()const{return this->empty();}
    void Add(const T& v){this->push_back(v);}
    void SetNumUninitialized(size_t n){this->resize(n);}
    T* GetData(){return this->data();}
    void Reset(){this->clear();}
};
struct FString:std::string {
    using std::string::string;
    FString(const std::string& s):std::string(s){}
    const char* operator*()const{return this->c_str();}
    bool StartsWith(const char* s)const{return starts_with(s);}
    bool EndsWith(const char* s)const{return ends_with(s);}
    int32 Len()const{return (int32)size();}
    template<class... Args>static FString Printf(const char* fmt,Args... args){
        char b[4096];std::snprintf(b,sizeof b,fmt,args...);return b;
    }
    static FString FromInt(int i){return std::to_string(i);}
};
inline FString operator/(const FString& a,const FString& b){return FString(a+"/"+b);}
inline FString operator+(const FString& a,const char* b){FString r(a);r+=b;return r;}
struct FPaths{static FString ProjectContentDir(){return "Content";}};
struct FFileHelper{
    static bool LoadFileToArray(TArray<uint8>& data,const char* file){
#ifdef MECH_COMPARE_ABYSS
        // Isolated authored-scale comparison. Only the three matched render/BVH
        // pairs are redirected. Never modify the packaged assets or their path.
        std::string trial(file);
        for(int id=1;id<=3;id++){
            const auto key="k0"+std::to_string(id);
#ifdef MECH_ORIGINAL
            const std::string version=id==3?"_m04":"_m02";
#else
            const std::string version="_s01";
#endif
            for(const auto* ext:{".utm",".uth"}){
                if(trial=="Content/Payload/"+key+ext)trial="Art/Abyss/"+key+version+ext;
            }
        }
        std::ifstream f(trial,std::ios::binary|std::ios::ate);
#else
        std::ifstream f(file,std::ios::binary|std::ios::ate);
#endif
        if(!f)return false;
        data.resize(size_t(f.tellg()));f.seekg(0);
        f.read((char*)data.data(),data.size());return f.good();
    }
    static void SaveStringToFile(const FString& s,const char* f){std::ofstream(f)<<s;std::printf("%s",*s);}
};
struct FArchive {
    TArray<uint8> source;
    const TArray<uint8>* p=&source;
    size_t pos=0;bool bad=false;
    FArchive()=default;
    FArchive(const TArray<uint8>& buf):p(&buf){}
    int64 TotalSize()const{return int64(p->size());}
    int64 Tell()const{return int64(pos);}
    void Seek(int64 i){pos=size_t(i);}
    void Serialize(void* out,size_t n){if(pos+n>p->size()){bad=true;return;}std::memcpy(out,p->data()+pos,n);pos+=n;}
    bool IsError()const{return bad;}
    FArchive& operator<<(uint32& n){Serialize(&n,4);return *this;}
};
using FMemoryReader=FArchive;
struct IFileManager{
    static IFileManager Get(){return {};}
    void MakeDirectory(const char* p,bool){std::filesystem::create_directories(p);}
    FArchive* CreateFileReader(const char* path){auto r=std::make_unique<FArchive>();if(!FFileHelper::LoadFileToArray(r->source,path))return nullptr;return r.release();}
};
struct FRandomStream{
    std::uint32_t seed;
    float FRandRange(float a,float b){seed=seed*196314165u+907633515u;return a+(b-a)*(float(seed>>9)/8388608.f);}
};
constexpr float PI=3.14159265359f;
constexpr double Rad=3.141592653589793/180.;
struct FVector3f {
    float X,Y,Z;
    float operator[](int k)const{return (&X)[k];}
    bool ContainsNaN()const{return !std::isfinite(X+Y+Z);}
};
struct FRotator;
struct FVector{
    double X=0,Y=0,Z=0;
    static const FVector ZeroVector,DownVector,UpVector,ForwardVector,RightVector;
    FVector()=default;
    FVector(double v):X(v),Y(v),Z(v){}
    FVector(FVector3f v):X(v.X),Y(v.Y),Z(v.Z){}
    FVector(double x,double y,double z):X(x),Y(y),Z(z){}
    double& operator[](int k){return (&X)[k];}
    double operator[](int k)const{return (&X)[k];}
    double operator|(FVector v)const{return X*v.X+Y*v.Y+Z*v.Z;}
    FVector operator^(FVector v)const{return {Y*v.Z-Z*v.Y,Z*v.X-X*v.Z,X*v.Y-Y*v.X};}
    FVector operator-()const{return {-X,-Y,-Z};}
    FVector operator-(FVector v)const{return {X-v.X,Y-v.Y,Z-v.Z};}
    FVector operator+(FVector v)const{return {X+v.X,Y+v.Y,Z+v.Z};}
    FVector operator*(double x)const{return {x*X,x*Y,x*Z};}
    FVector operator*(FVector x)const{return {x.X*X,x.Y*Y,x.Z*Z};}
    FVector operator/(double x)const{return *this*(1./x);}
    FVector operator/(FVector v)const{return {X/v.X,Y/v.Y,Z/v.Z};}
    FVector& operator+=(FVector v){return *this=*this+v;}
    FVector& operator-=(FVector v){return *this=*this-v;}
    FVector& operator*=(double v){return *this=*this*v;}
    FVector& operator/=(double v){return *this=*this/v;}
    double SizeSquared2D()const{return X*X+Y*Y;}
    double SizeSquared()const{return SizeSquared2D()+Z*Z;}
    double Size()const{return std::sqrt(SizeSquared());}
    double Size2D()const{return std::sqrt(SizeSquared2D());}
    bool ContainsNaN()const{return !std::isfinite(X+Y+Z);}
    bool Normalize(double e=1.e-8){if(SizeSquared()<e)return false;*this/=Size();return true;}
    FVector GetSafeNormal(double e=1.e-8,FVector fallback=ZeroVector)const{return SizeSquared()<e?fallback:*this/Size();}
    FVector GetSafeNormal2D(double e=1.e-8,FVector fallback=ZeroVector)const{return FVector(X,Y,0).GetSafeNormal(e,fallback);}
    FVector GetClampedToMaxSize(double x)const{return SizeSquared()<=x*x?*this:GetSafeNormal()*x;}
    FVector GetClampedToMaxSize2D(double x)const{return SizeSquared2D()<=x*x?*this:GetSafeNormal2D()*x+FVector(0,0,Z);}
    bool IsNearlyZero(double t=1.e-4)const{return std::abs(X)<=t&&std::abs(Y)<=t&&std::abs(Z)<=t;}
    bool Equals(FVector v,double t=1.e-4)const{return (*this-v).IsNearlyZero(t);}
    static double DistSquared(FVector a,FVector b){return (a-b).SizeSquared();}
    static double Distance(FVector a,FVector b){return (a-b).Size();}
    static double Dist(FVector a,FVector b){return Distance(a,b);}
    static double Dist2D(FVector a,FVector b){return (a-b).Size2D();}
    static FVector VectorPlaneProject(FVector v,FVector n){return v-n*(v|n);}
    FVector ComponentMin(FVector v)const{return {std::min(v.X,X),std::min(v.Y,Y),std::min(v.Z,Z)};}
    FVector ComponentMax(FVector v)const{return {std::max(v.X,X),std::max(v.Y,Y),std::max(v.Z,Z)};}
    FVector RotateAngleAxis(double angle,FVector v)const {
        const double c=std::cos(angle*Rad);
        return *this*c+(v^*this)*std::sin(angle*Rad)+v*((1.-c)*(v|*this));
    }
    FRotator Rotation()const;
};
const FVector FVector::ZeroVector{},FVector::DownVector(0,0,-1),FVector::UpVector(0,0,1),FVector::ForwardVector(1,0,0),FVector::RightVector(0,1,0);
inline FVector operator*(double a,FVector b){return b*a;}
struct FQuat{
    double X=0,Y=0,Z=0,W=1;
    static const FQuat Identity;
    FQuat()=default;
    FQuat(double x,double y,double z,double w):X(x),Y(y),Z(z),W(w){}
    FQuat(FVector v,double a){double k=std::sin(a*.5);X=k*v.X;Y=k*v.Y;Z=k*v.Z;W=std::cos(a*.5);}
    FQuat operator*(double n)const{return {X*n,Y*n,Z*n,W*n};}
    FQuat operator*(FQuat b)const{return {
        W*b.X+X*b.W+Y*b.Z-Z*b.Y,W*b.Y+Y*b.W+Z*b.X-X*b.Z,
        W*b.Z+Z*b.W+X*b.Y-Y*b.X,W*b.W-X*b.X-Y*b.Y-Z*b.Z};}
    FQuat operator+(FQuat b)const{return {X+b.X,Y+b.Y,Z+b.Z,W+b.W};}
    double operator|(FQuat b)const{return X*b.X+Y*b.Y+Z*b.Z+W*b.W;}
    FRotator Rotator() const;
    FQuat Inverse()const{return {-X,-Y,-Z,W};}
    FQuat GetNormalized()const{return (*this|*this)>1.e-18?*this*(1./std::sqrt(*this|*this)):FQuat();}
    double AngularDistance(FQuat b)const{return 2.*std::acos(std::min(1.,std::abs(*this|b)));}
    FVector RotateVector(FVector v)const{FVector u(X,Y,Z),t=(u^v)*2.;return v+t*W+(u^t);}
    FVector UnrotateVector(FVector v)const{return Inverse().RotateVector(v);}
    static FQuat FindBetweenNormals(FVector a,FVector b){
        FVector v=a^b;double s=1.+(a|b);
        if(s<1.e-6){s=0;v=std::abs(a.X)>std::abs(a.Y)?FVector(-a.Z,0,a.X):FVector(0,-a.Z,a.Y);}
        return FQuat(v.X,v.Y,v.Z,s).GetNormalized();
    }
    static FQuat Slerp(FQuat a,FQuat b,double t){
        if((a|b)<0)b=b*(-1.);
        double d=a|b,theta=std::acos(std::min(d,1.));
        if(d>=.9999)return (a*(1.-t)+b*t).GetNormalized();
        return (a*(std::sin(theta*(1.-t))/std::sin(theta))+b*(std::sin(theta*t)/std::sin(theta))).GetNormalized();
    }
};
const FQuat FQuat::Identity{};
struct FRotator{
    double Pitch=0,Yaw=0,Roll=0;
    static const FRotator ZeroRotator;
    FRotator()=default;
    FRotator(double p,double y,double r):Pitch(p),Yaw(y),Roll(r){}
    FQuat Quaternion()const{return FQuat({0,0,1},Rad*Yaw)*FQuat({0,1,0},-Rad*Pitch)*FQuat({1,0,0},-Rad*Roll);}
    FVector Vector()const{return Quaternion().RotateVector(FVector::ForwardVector);}
    FVector RotateVector(FVector v)const{return Quaternion().RotateVector(v);}
    static double NormalizeAxis(double x){auto v=std::fmod(x,360.);if(v<0)v+=360.;return v>180.?v-360.:v;}
};
const FRotator FRotator::ZeroRotator{};
inline FRotator FQuat::Rotator()const{
    const auto A=RotateVector({1.,0.,0.}),B=RotateVector({0.,1.,0.}),C=RotateVector({0.,0.,1.});
    return {std::atan2(A.Z,A.Size2D())/Rad,std::atan2(A.Y,A.X)/Rad,std::atan2(-B.Z,C.Z)/Rad};
}
inline FRotator FVector::Rotation()const{return {std::atan2(Z,Size2D())/Rad,std::atan2(Y,X)/Rad,0};}
struct FTransform{
    FQuat q;FVector t;
    FTransform()=default;
    FTransform(FQuat r,FVector pos):q(r),t(pos){}
    FTransform(FRotator r,FVector pos):q(r.Quaternion()),t(pos){}
    const FQuat& GetRotation()const{return q;}
    const FVector& GetLocation()const{return t;}
    void SetRotation(FQuat v){q=v;}
    void SetLocation(FVector v){t=v;}
    void AddToTranslation(FVector v){t+=v;}
    FVector TransformPosition(FVector v)const{return q.RotateVector(v)+t;}
    FVector InverseTransformPosition(FVector v)const{return q.Inverse().RotateVector(v-t);}
    FVector TransformVectorNoScale(FVector v)const{return q.RotateVector(v);}
    FVector InverseTransformVectorNoScale(FVector v)const{return q.Inverse().RotateVector(v);}
};
namespace FMath {
    using std::abs;
    template<class T>auto Abs(T a){return abs(a);}
    template<class T>auto Square(T a){return a*a;}
    template<class T,class U>auto Min(T a,U b){return a<b?a:b;}
    template<class T,class U>auto Max(T a,U b){return a>b?a:b;}
    template<class T,class U,class V>auto Clamp(T x,U a,V b){return Max(a,Min(b,x));}
    template<class T,class U,class V>auto Lerp(T x,U y,V f){return x+(y-x)*f;}
    template<class T>auto SmoothStep(T a,T b,T p){auto t=Clamp((p-a)/(b-a),T(0),T(1));return t*t*(T(3)-T(2)*t);}
    inline float FInterpTo(float a,float b,float d,float n){return std::abs(a-b)<.0001f||n<=0?b:Lerp(a,b,Clamp(n*d,0.f,1.f));}
    inline float FInterpConstantTo(float a,float b,float d,float n){return a+Clamp(b-a,-d*n,d*n);}
    inline FVector VInterpTo(FVector a,FVector b,float d,float n){return (a-b).SizeSquared()<.0001||n<=0?b:Lerp(a,b,Clamp(n*d,0.f,1.f));}
    template<class T>auto Sqrt(T x){return std::sqrt(x);}
    template<class T>auto Cos(T x){return std::cos(x);}
    template<class T>auto Sin(T x){return std::sin(x);}
    template<class T>auto Tan(T x){return std::tan(x);}
    template<class T>auto Atan(T x){return std::atan(x);}
    template<class T,class U>auto Atan2(T x,U y){return std::atan2(x,y);}
    template<class T>auto Exp(T x){return std::exp(x);}
    template<class T>auto Exp2(T x){return std::exp2(x);}
    template<class T,class U>auto Fmod(T a,U b){return std::fmod(a,b);}
    template<class T>auto FindDeltaAngleDegrees(T a,T b){auto d=b-a;return d>180?d-360:d< -180?d+360:d;}
    template<class T>auto RadiansToDegrees(T v){return v*T(180./3.141592653589793);}
    template<class T>auto DegreesToRadians(T v){return v*T(Rad);}
    inline int32 RoundToInt(double v){return int32(std::floor(v+.5));}
    inline int32 FloorToInt(double v){return int32(std::floor(v));}
    inline int32 CeilToInt(double v){return int32(std::ceil(v));}
    inline bool IsNearlyEqual(double a,double b,double t=1.e-8){return Abs(a-b)<=t;}
    inline FVector ClosestPointOnSegment(FVector p,FVector a,FVector b){
        FVector ab=b-a;return a+ab*Clamp(((p-a)|ab)/Max(1.e-20,ab.SizeSquared()),0.,1.);
    }
    inline FVector ClosestPointOnTriangleToPoint(FVector p,FVector a,FVector b,FVector c){
        const FVector x=b-a,y=c-a,q=p-a;
        const double d1=x|q,d2=y|q;
        if(d1<=0&&d2<=0)return a;
        const double d3=x|(p-b),d4=y|(p-b);
        if(d3>=0&&d4<=d3)return b;
        const double r=d1*d4-d3*d2;
        if(r<=0&&d1>=0&&d3<=0)return a+x*(d1/(d1-d3));
        const double d5=x|(p-c),d6=y|(p-c);
        if(d6>=0&&d5<=d6)return c;
        const double s=d5*d2-d1*d6;
        if(s<=0&&d2>=0&&d6<=0)return a+y*(d2/(d2-d6));
        const double t=d3*d6-d5*d4;
        if(t<=0&&d4>=d3&&d5>=d6)return b+(c-b)*((d4-d3)/((d4-d3)+(d5-d6)));
        return a+(x*s+y*r)/(t+s+r);
    }
}

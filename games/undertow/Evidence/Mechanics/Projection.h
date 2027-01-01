// Project the actual authored triangle mesh in false colour. This is a QA
// instrument; no textures, game lighting, cameras, or Unreal renderer are run.
#pragma once
namespace Plate {
struct FPixel{uint8 B,G,R;};
constexpr int W=480,H=380;
struct FPanel{
    std::vector<double> Z;
    std::vector<FPixel> Pixels;
    FVector Origin,Look,Side,Up;
    double Scale=3.6;
    explicit FPanel(FVector Centre,double Yaw,double Pitch,double Zoom):Origin(Centre),Scale(Zoom){
        Look=FRotator(Pitch,Yaw,0).Vector();
        Side=(FVector::UpVector^Look).GetSafeNormal();
        Up=Look^Side;
        Z.resize(W*H,1.e8);Pixels.resize(W*H);
        for(int y=0;y<H;y++)for(int x=0;x<W;x++){
            const bool Grid=x%40==0||y%40==0;
            Pixels[x+y*W]=Grid?FPixel{53,48,42}:FPixel{40,35,30};
        }
    }
    FVector Pixel(FVector World)const{
        const FVector Q=World-Origin;
        return {W*.5+Scale*(Q|Side),H*.5-Scale*(Q|Up),Q|Look};
    }
    void P(int x,int y,FPixel c){
        if(x>=0&&x<W&&y>=0&&y<H)Pixels[x+y*W]=c;
    }
    void Line(FVector a,FVector b,FPixel c){
        const auto u=Pixel(a),v=Pixel(b);const int d=int((u-v).Size2D()+1.);
        for(int k=0;k<=d;k++){
            const auto q=FMath::Lerp(u,v,double(k)/d);P(int(q.X),int(q.Y),c);
        }
    }
    void Mark(FVector p,FPixel c){
        const auto q=Pixel(p);
        for(int n=-4;n<=4;n++){P(int(q.X)+n,int(q.Y),c);P(int(q.X),int(q.Y)+n,c);}
    }
    void Triangle(FVector a,FVector b,FVector c,FPixel color){
        if(std::max({a.X,b.X,c.X})<0||std::max({a.Y,b.Y,c.Y})<0||std::min({a.X,b.X,c.X})>=W||std::min({a.Y,b.Y,c.Y})>=H)return;
        const int x0=std::max(0,int(std::floor(std::min({a.X,b.X,c.X})))),x1=std::min(int(W)-1,int(std::ceil(std::max({a.X,b.X,c.X}))));
        const int y0=std::max(0,int(std::floor(std::min({a.Y,b.Y,c.Y})))),y1=std::min(int(H)-1,int(std::ceil(std::max({a.Y,b.Y,c.Y}))));
        const auto p=b-a,q=c-a;
        const auto N=p^q;
        if(std::abs(N.Z)<1.e-8)return;
        const double r=1./N.Z;
        const double Light=.23+.77*std::abs(N.GetSafeNormal()|FVector(-.54,-.66,-.518));
        const FPixel Shade{uint8(color.B*Light),uint8(color.G*Light),uint8(color.R*Light)};
        for(int y=y0;y<=y1;y++)for(int x=x0;x<=x1;x++){
            const double s=(x+.5-a.X),t=(y+.5-a.Y);
            const double i=(s*q.Y-t*q.X)*r,j=(t*p.X-s*p.Y)*r;
            if(i<0.||j<0.||i+j>1.)continue;
            const double Depth=a.Z+i*p.Z+j*q.Z;
            const int k=x+y*W;
            if(Depth<Z[k]){Z[k]=Depth;Pixels[k]=Shade;}
        }
    }
    void Render(const FBoneSet& Bones,const FSounding& S,bool Beast){
        for(auto* Part:Bones.Order){
            if(!Part->Visible)continue;
            auto World=Bones.World(Part);
            const FVector rel=World.GetLocation()-S.Pilot;
            if(rel.Size()>165.)continue;
            const auto& name=Part->Id;
            FPixel Color={216,212,202};
            if(Beast){
                Color={160,160,224};
                if(name=="Head"||name=="Maw"||name=="Tongue")Color={91,164,241};
                else if(name.starts_with("Fin")||name.starts_with("Fan")||name.starts_with("Palp"))Color={231,178,143};
                else if(name.starts_with("Tail")||name=="Fluke")Color={152,188,197};
                else if(name.starts_with("Paw")||name.starts_with("Hook")||name.starts_with("Thumb"))
                    Color=name.ends_with("P")?FPixel{220,190,82}:FPixel{119,219,240};
                else if(name.starts_with("Toe")||name.starts_with("Heel"))Color={232,189,90};
            }
            else if(name=="Pelvis"||name=="Hull"||name=="Head")Color={196,184,170};
            else if(name=="Talon"||name=="Press"||name=="KnuckleS"||name=="KnuckleP"||name=="CurlS"||name=="CurlP"||name=="ThumbS"||name=="ThumbP")
                Color={65,169,252};
            else if(name=="Bolt"||name.starts_with("Blade")||name=="Muzzle"||name=="Rails"||name=="Breech")Color={232,214,76};
            else if(name.starts_with("Rotor")||name.starts_with("Cap")||name.starts_with("Vane"))Color={198,180,165};
            else if(name.ends_with("P"))Color={215,177,105};
            std::vector<FVector> XY;XY.reserve(Part->Vertices.size());
            double Min=1.e6;
            for(auto X:Part->Vertices){
                const FVector V=World.TransformPosition(FVector(X));
                Min=std::min(Min,V.Z);XY.push_back(Pixel(V));
            }
            if(!Beast&&Min<FTideFrame::Floor-.1)Color={47,53,252};
            const auto& indices=Part->Indices;
            for(size_t i=0;i<indices.size();i+=3)Triangle(XY[indices[i]],XY[indices[i+1]],XY[indices[i+2]],Color);
        }
    }
};
struct FSheet{
    int w=0,h=0;
    std::vector<FPixel> Pixels;
    FSheet(int Across,int Down):w(W*Across),h(H*Down),Pixels(w*h){}
    void Put(int x,int y,const FPanel& Cell){
        for(int r=0;r<H-1;r++)std::memcpy(Pixels.data()+w*(y*H+r)+x*W,Cell.Pixels.data()+W*r,(W-1)*sizeof(FPixel));
    }
    void Write(const FString& Name){
        std::ofstream f(*(Name+".bmp"),std::ios::binary);
        auto field=[&](int32 v,int bytes=4){f.write((char*)&v,bytes);};
        field(0x4d42,2);field(54+w*h*3);field(0);field(54);field(40);field(w);field(-h);
        field(1,2);field(24,2);field(0);field(3*w*h);field(3780);field(3780);field(0);field(0);
        f.write((char*)Pixels.data(),w*h*3);
    }
};
static int Swimmer(int Variant,const char* Subfolder){
    FBoneSet Beast;
    if(!Beast.Load(*FString::Printf("k%02d",Variant+1)))return 3;
    FSheet Sheet(4,3);
    const auto path=FString::Printf("%s/beast%02d",Subfolder,Variant+1);
    const auto& Spec=FAbyssProfile::For(Variant);
    using E=ELeviathan;
    const struct Observation{
        E Move;const char* Name;double Phase;double Look,Pitch;int Hand;
    } Samples[]={
        {E::Recover,"rest",.03,144.,-8.,0},{E::Recover,"profile",.04,88.,-6.,0},
        {E::Bite,"cock",.56,88.,-6.,0},{E::Bite,"commit",.88,88.,-6.,0},
        {E::Rake,"starboard-up",.51,-143.,-17.,0},{E::Rake,"starboard-cross",.84,-143.,-17.,0},
        {E::Rake,"port-up",.51,143.,-17.,1},{E::Rake,"port-cross",.84,143.,-17.,1},
        {E::Ring,"song",.83,153.,-10.,0},{E::Breach,"breach",.73,122.,-9.,0},
        {E::Exposed,"stagger",.32,144.,-8.,0},{E::Sunk,"sink",.58,144.,-8.,0}
    };
    int Bad=0,Panel=0;
    for(const auto& X:Samples){
        FSounding S;
        const float Span=X.Move==E::Bite?Spec.Windup:X.Move==E::Rake?Spec.Swipe:
            X.Move==E::Ring?Spec.Howl:X.Move==E::Breach?Spec.Breach:X.Move==E::Exposed?Spec.Exposed:2.85f;
        TrialLab::Set(S,Variant,Variant,X.Move==E::Breach?45.:58.,0,X.Move,Span);
        S.Pattern=X.Hand;
        if(X.Move==E::Sunk){S.Boss=0;S.Change(EWatch::Victory);}
        if(X.Move==E::Breach)S.Physics.Depth=-39.f;
        if(X.Move==E::Ring)S.Foe.X=92.;
        auto& Animal=S.Physics.Animal;
        Animal.Solve(S);
        for(int k=0;k<700&&S.Move==X.Move&&S.MoveRatio()<X.Phase;k++)TrialLab::Beat(S);
        if(S.Move!=X.Move||S.MoveRatio()+.01<X.Phase)++Bad;
        FArticulation::Beast(Beast,Animal);
        auto At=Animal.Link[0].GetLocation();
        const double Scale=Variant==0?3.87:Variant==1?3.53:3.72;
        FPanel Image(At+FVector(0.,0.,Variant==1?8.:2.),S.FoeYaw+X.Look,X.Pitch,Scale);
        Image.Render(Beast,S,true);
        Image.Line(S.Foe+FVector(-103,0,FTideFrame::Floor),S.Foe+FVector(103,0,FTideFrame::Floor),{75,98,129});
        Image.Line(S.Foe+FVector(-103,0,0.),S.Foe+FVector(103,0,0.),{133,105,51});
        if(S.Physics.LastContact.Hit())Image.Mark(S.Physics.LastContact.At,{28,232,254});
        Sheet.Put(Panel%4,Panel/4,Image);
        double Low=1.e9,High=-1.e9,Drift=0.;
        std::string Which;
        for(auto* P:Beast.Order){
            auto T=Beast.World(P);
            Drift=std::max(Drift,FVector::Distance(T.GetLocation(),Animal.Link[Animal.Find(P->Id)].GetLocation()));
            const auto U=T.GetRotation().UnrotateVector(FVector::UpVector);
            for(auto V:P->Vertices){
                const double Height=U.X*V.X+U.Y*V.Y+U.Z*V.Z+T.GetLocation().Z;
                if(Height<Low){Low=Height;Which=P->Id;}
                High=std::max(High,Height);
            }
        }
        const auto Mouth=Beast.Get("Maw")->Relative.GetRotation().Rotator().Pitch;
        if(Drift>.0001||Mouth<Spec.JawOpen-.08||Mouth>Spec.JawClose+.08)++Bad;
        std::printf("K%02d #%02d %-17s move %d/%d phase %.3f z %.2f..%.2f low %-7s jaw %.3f mount %.6f\n",Variant+1,Panel++,X.Name,int(X.Move),int(S.Move),S.MoveRatio(),Low,High,Which.c_str(),Mouth,Drift);
    }
    Sheet.Write(path);
    std::printf("K%02d poses %d invalid %d\n",Variant+1,Panel,Bad);
    return Bad?1:0;
}
static int Run(int Frame,const char* Subfolder){
    FBoneSet Rig,Beast;
    if(!Rig.Load(*FString::Printf("m%02d",Frame+1))||!Beast.Load(*FString::Printf("k%02d",Frame+1)))return 3;
    FSheet Sheet(4,3);
    const auto path=FString::Printf("%s/frame%02d",Subfolder,Frame+1);
    std::ofstream data(*(path+".csv"));
    data<<"frame,tag,clock,show,part,x,y,z,qx,qy,qz,qw,minimum,relative_speed\n";
    auto Capture=[&](FSounding& S,int Panel,const char* Tag,bool Enemy=false){
        FArticulation::Rig(Rig,S);S.Engine.Apply(Rig,S);FArticulation::Beast(Beast,S.Physics.Animal);
        FPanel Image(S.Pilot+FVector(Enemy?25.:6.,0.,Frame==2?31.:24.),Panel==3||Panel==4||Panel==7?142.:110.,-5.,Enemy?3.55:Frame==2?3.78:4.36);
        if(Enemy)Image.Render(Beast,S,true);
        Image.Render(Rig,S,false);
        const auto& M=S.Physics.Machine;
        Image.Line(S.Pilot+FVector(-125.,0.,-10.3),S.Pilot+FVector(125.,0.,-10.3),{130,150,163});
        if(S.Left==1)Image.Mark(M.CutTip,{45,240,255});
        if(S.Left==2)Image.Mark(M.Muzzle,{45,240,255});
        Image.Mark(M.Knuckles,{37,178,255});
        if(S.Physics.Line.Live)Image.Line(M.Socket,S.Physics.Line.Hook,{218,180,74});
        Sheet.Put(Panel%4,Panel/4,Image);
        double Min=1.e6;std::string Which;
        for(auto* Part:Rig.Order){
            auto Pose=Rig.World(Part);
            auto p=Pose.GetLocation();auto q=Pose.GetRotation();
            double Z=1.e6;
            for(auto X:Part->Vertices)Z=std::min(Z,Pose.TransformPosition(FVector(X)).Z-FTideFrame::Floor);
            if(Part->Visible&&Z<Min){Min=Z;Which=Part->Id;}
            data<<Panel<<","<<Tag<<","<<S.Clock<<","<<Part->Visible<<","<<Part->Id<<","<<p.X<<","<<p.Y<<","<<p.Z<<","<<q.X<<","<<q.Y<<","<<q.Z<<","<<q.W<<","<<Z<<",0\n";
        }
        std::printf("M%02d %02d %-10s deck %+6.2f %-12s arm drift %.5f charge %.2f combo %d\n",Frame+1,Panel,Tag,Min,Which.c_str(),
            FVector::Distance(Rig.Point("Talon"),M.LeftHand.GetLocation()),S.Charge,S.Physics.Motion.ComboStep);
    };
    using namespace TrialLab;
    for(int Scene=0;Scene<12;Scene++){
        FSounding S;int Tool=Scene==8?2:Scene==7||Scene==0||Scene==2||Scene==11?1:0;
        Set(S,Frame,Frame,Scene==9||Scene==10?50.:Scene==7?61.:Scene==5?57.:216.,Tool);
        const int Stop[12]={24,138,180,167,121,147,95,147,102,72,170,220};
        const char* Labels[12]={"carry","stride","kneel","side","guard","impact","wind","slash","rail","grip","fling","loss"};
        for(int k=0;k<Stop[Scene];k++){
            FOrder O;
            if(Scene==1)O.Forward=1.f;
            if(Scene==2)O.Crouch=true;
            if(Scene==3){O.Right=1.f;O.Dash=k==120;}
            if(Scene==4)O.Anchor=true;
            if(Scene==5||Scene==6)O.Charge=k<103;
            if(Scene==7||Scene==8)O.Line=k<107;
            if(Scene==9||Scene==10)O.Grab=k==2||k==83;
            if(Scene==11&&k==76)S.Receive(121.f);
            Beat(S,O);
        }
        Capture(S,Scene,Labels[Scene],Scene==5||Scene==7||Scene==9||Scene==10);
    }
    Sheet.Write(path);return 0;
}
}

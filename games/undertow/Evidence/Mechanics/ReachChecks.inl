// Build once for a consistent CPU snapshot. Each test is still executable
// as a standalone runner, and returns its original status without filtering.
#define main ContactGridMain
#include "GripPressure.inl"
#undef main
#define main OpeningGridMain
#include "DeploymentGrid.inl"
#undef main
#define main EscortGridMain
#include "EscortGrip.inl"
#undef main
#define main TandemGridMain
#include "TandemGrip.inl"
#undef main
int main(int argc,char** argv){
    const std::string Scenario=argc>1?argv[1]:"suite";
    if(Scenario.rfind("open",0)==0)return OpeningGridMain(argc,argv);
    if(Scenario.rfind("wing",0)==0)return EscortGridMain(argc,argv);
    if(Scenario.rfind("pressure",0)==0)return ContactGridMain(argc,argv);
    if(Scenario.rfind("tandem",0)==0)return TandemGridMain(argc,argv);
    return SharedDiagnosticsMain(argc,argv);
}

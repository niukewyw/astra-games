using UnrealBuildTool;
public class UndertowTarget : TargetRules
{
    public UndertowTarget(TargetInfo info) : base(info)
    {
        Type = TargetType.Game;
        DefaultBuildSettings = BuildSettingsVersion.V8;
        IncludeOrderVersion = EngineIncludeOrderVersion.Unreal5_9;
        ExtraModuleNames.Add("Undertow");
    }
}

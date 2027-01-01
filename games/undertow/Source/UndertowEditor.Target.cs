using UnrealBuildTool;
public class UndertowEditorTarget : TargetRules
{
    public UndertowEditorTarget(TargetInfo info) : base(info)
    {
        Type = TargetType.Editor;
        DefaultBuildSettings = BuildSettingsVersion.V8;
        IncludeOrderVersion = EngineIncludeOrderVersion.Unreal5_9;
        ExtraModuleNames.Add("Undertow");
    }
}

using System;
using System.IO;

public sealed class SettingsStore
{
    public string RootDirectory { get; }
    private string FilePath => Path.Combine(RootDirectory, "settings.json");
    private SettingsStore(string directory) => RootDirectory = Path.GetFullPath(directory);
    public static SettingsStore OpenDefault() => new SettingsStore(VerifiedJson.DirectoryFor("Settings"));

#if UNITY_EDITOR
    public static SettingsStore OpenTest(Guid suite) =>
        new SettingsStore(Path.Combine(Path.GetTempPath(), "IronTideExclusion-SettingsTests", suite.ToString("N")));
#endif

    public bool TrySave(GameSettings settings, out string error)
    {
        if (settings == null) { error = "missing_data"; return false; }
        var snapshot = settings.Clone();
        if (!snapshot.Validate(out error)) return false;
        return VerifiedJson.Save(FilePath, snapshot, Check, out error);
    }

    public bool TryLoad(out GameSettings settings, out bool fromBackup, out string error)
    {
        if (VerifiedJson.Load(FilePath, Check, out settings, out fromBackup, out error)) return true;
        settings = GameSettings.Defaults();
        return false;
    }

    private static VerifiedJson.Record Check(GameSettings settings)
    {
        if (settings.version > GameSettings.CurrentVersion) return VerifiedJson.Record.Unsupported;
        return settings.UpgradeFromDisk() && settings.Validate(out _) ? VerifiedJson.Record.Valid : VerifiedJson.Record.Invalid;
    }
}

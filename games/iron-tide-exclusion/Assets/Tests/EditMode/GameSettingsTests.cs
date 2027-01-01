using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using NUnit.Framework;
using UnityEngine;

public sealed class GameSettingsTests
{
    private SettingsStore store;
    private Guid suite;
    private string SettingsPath => Path.Combine(store.RootDirectory, "settings.json");

    [SetUp]
    public void SetUp()
    {
        suite = Guid.NewGuid();
        store = SettingsStore.OpenTest(suite);
        Assert.That(Directory.Exists(store.RootDirectory), Is.False);
    }

    [TearDown]
    public void TearDown()
    {
        string expected = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "IronTideExclusion-SettingsTests", suite.ToString("N")));
        Assert.That(store.RootDirectory, Is.EqualTo(expected));
        if (!Directory.Exists(expected)) return;
        foreach (string file in Directory.GetFiles(expected)) File.Delete(file);
        Directory.Delete(expected, false);
    }

    [Test]
    public void HintTypeDoesNotDependOnButtonOrTranslation()
    {
        InteractionHint status="按 E 仍在等待";
        Assert.That(status.Visible && !status.CanUse);
        var action=InteractionHint.Use("重新连接");
        Assert.That(action.CanUse && action.Text=="重新连接");
        Assert.That(!default(InteractionHint).Visible);
        Assert.That(!InteractionHint.Use("").CanUse);
    }

    [Test]
    public void HintPreferencePersistsAlongsideSideButtons()
    {
        var settings=GameSettings.Defaults();
        Assert.That(!settings.hideHints);
        settings.hideHints=true;
        Assert.That(settings.TryBind(BindingAction.Interact,KeyCode.Mouse4,out _));
        Assert.That(store.TrySave(settings,out _));
        Assert.That(store.TryLoad(out var restored,out bool recovered,out _) && !recovered);
        Assert.That(restored.hideHints);
        Assert.That(HeliosUI.KeyName(restored.Binding(BindingAction.Interact)),Is.EqualTo("鼠标侧键 2"));
        Assert.That(HeliosUI.Glyph(restored.Binding(BindingAction.Interact)),Is.EqualTo("M5"));
        Assert.That(settings.Clone().hideHints);
    }

    [Test]
    public void HintShortcutReportsThePersistedState()
    {
        var active = GameSettings.Defaults();
        var notice = ProductMenuController.ChangeHints(active, false, store);
        Assert.That(notice.text, Is.EqualTo("操作提示已关闭"));
        Assert.That(store.TryLoad(out var saved, out var backup, out _) && !backup && saved.hideHints);
    }

    [TestCase(false, false)]
    [TestCase(true, true)]
    public void HintShortcutKeepsLockedOrNewerFilesAndReportsTemporaryChange(bool newer, bool enable)
    {
        var active = GameSettings.Defaults();
        active.hideHints = enable;
        active.fieldOfView = 93;
        Assert.That(store.TrySave(active, out _));
        if (newer) File.WriteAllText(SettingsPath, "{\"format\":2}", new UTF8Encoding(false));
        string backup = Path.ChangeExtension(SettingsPath, ".bak");
        var before = File.ReadAllBytes(SettingsPath);
        var previous = File.ReadAllBytes(backup);
        // Lock only this test's settings file. The other case exercises
        // the reader's refusal to replace a newer record format.
        using (var held = newer ? null : File.Open(SettingsPath, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            var notice = ProductMenuController.ChangeHints(active, enable, store);
            Assert.That(notice.text, Does.StartWith(enable ? "操作提示已开启" : "操作提示已关闭"));
            Assert.That(notice.text, Does.Contain("仅本次生效"));
            Assert.That(active.hideHints, Is.EqualTo(!enable));
            Assert.That(active.fieldOfView, Is.EqualTo(93));
        }
        Assert.That(File.ReadAllBytes(SettingsPath), Is.EqualTo(before));
        Assert.That(File.ReadAllBytes(backup), Is.EqualTo(previous));
    }

    [Test]
    public void DefaultsAreCompleteDistinctAndUsable()
    {
        var settings = GameSettings.Defaults();
        Assert.That(settings.Validate(out _), Is.True);
        var keys = new HashSet<KeyCode>();
        foreach (BindingAction action in Enum.GetValues(typeof(BindingAction)))
        {
            var key = settings.Binding(action);
            Assert.That(key, Is.Not.EqualTo(KeyCode.None));
            Assert.That(keys.Add(key), Is.True);
        }
        Assert.That(keys.Count, Is.EqualTo(28));
        Assert.That((int)BindingAction.Deploy,Is.EqualTo(24));
        Assert.That((int)BindingAction.Guard,Is.EqualTo(26));
        Assert.That(settings.Binding(BindingAction.Guard),Is.EqualTo(KeyCode.T));
        Assert.That((int)BindingAction.SwapShoulder,Is.EqualTo(25));
        Assert.That(settings.Binding(BindingAction.SwapShoulder),Is.EqualTo(KeyCode.B));
        Assert.That(settings.Binding(BindingAction.ToggleView),Is.EqualTo(KeyCode.V));
        Assert.That(settings.Binding(BindingAction.Knife),Is.EqualTo(KeyCode.F));
        Assert.That(settings.Binding(BindingAction.Throw),Is.EqualTo(KeyCode.G));
        Assert.That(settings.Binding(BindingAction.CycleGear),Is.EqualTo(KeyCode.X));
        Assert.That(settings.Binding(BindingAction.Primary),Is.EqualTo(KeyCode.Alpha1));
        Assert.That(settings.Binding(BindingAction.Secondary),Is.EqualTo(KeyCode.Alpha2));
        Assert.That(settings.Binding(BindingAction.Magnetic),Is.EqualTo(KeyCode.Alpha3));
        Assert.That(settings.Binding(BindingAction.Deploy),Is.EqualTo(KeyCode.Alpha4));
        Assert.That((int)BindingAction.Inspect,Is.EqualTo(16));
        Assert.That(settings.Binding(BindingAction.Inspect), Is.EqualTo(KeyCode.I));
        Assert.That(settings.Binding(BindingAction.LeanLeft), Is.EqualTo(KeyCode.Z));
        Assert.That(settings.Binding(BindingAction.LeanRight), Is.EqualTo(KeyCode.C));
        Assert.That((int)BindingAction.Pause, Is.EqualTo(13));
        Assert.That(settings.Binding(BindingAction.Pause), Is.EqualTo(KeyCode.Escape));
        Assert.That(settings.Binding(BindingAction.Fire), Is.EqualTo(KeyCode.Mouse0));
        Assert.That(settings.Binding(BindingAction.Aim), Is.EqualTo(KeyCode.Mouse1));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void LegacyLayoutKeepsCustomKeysAndUpgradesOnlyInMemory(bool remapped)
    {
        var before=new GameSettings { version=1,fieldOfView=91,masterVolume=.39f };
        if(remapped)
        {
            Assert.That(before.TryBind(BindingAction.Interact,KeyCode.C,out _,true));
            Assert.That(before.TryBind(BindingAction.Pulse,KeyCode.Z,out _,true));
            Assert.That(before.TryBind(BindingAction.Sprint,KeyCode.X,out _,true));
        }
        // Write a real verified v1 record with only the fourteen original actions.
        string serialized=JsonUtility.ToJson(before);
        int index=serialized.IndexOf("\"bindings\":[",StringComparison.Ordinal);
        Assert.That(index,Is.GreaterThan(0));
        int start=serialized.IndexOf('[',index)+1;
        int end=serialized.IndexOf(']',start);
        var keys=serialized.Substring(start,end-start).Split(',');
        string legacy=serialized.Substring(0,start)+string.Join(",",keys,0,14)+serialized.Substring(end);
        var old=JsonUtility.FromJson<GameSettings>(legacy);
        Assert.That(VerifiedJson.Save(SettingsPath,old,v=>v.version==1?VerifiedJson.Record.Valid:VerifiedJson.Record.Invalid,out _));
        var bytes=File.ReadAllBytes(SettingsPath);
        Assert.That(store.TryLoad(out var after,out var fallback,out _));
        Assert.That(fallback,Is.False);
        Assert.That(after.version,Is.EqualTo(GameSettings.CurrentVersion));
        Assert.That(after.Validate(out _),Is.True);
        Assert.That(after.fieldOfView,Is.EqualTo(91));
        Assert.That(after.masterVolume,Is.EqualTo(.39f));
        for(int i=0;i<14;i++)Assert.That(after.Binding((BindingAction)i),Is.EqualTo(before.Binding((BindingAction)i)));
        Assert.That(File.ReadAllBytes(SettingsPath),Is.EqualTo(bytes));
        Assert.That(store.TrySave(after,out _));
        Assert.That(store.TryLoad(out var again,out _,out _));
        Assert.That(JsonUtility.ToJson(again),Is.EqualTo(JsonUtility.ToJson(after)));
    }

    [TestCase(3,17,0,KeyCode.I)]
    [TestCase(4,24,0,KeyCode.I)]
    [TestCase(5,25,0,KeyCode.I)]
    [TestCase(6,26,0,KeyCode.I)]
    [TestCase(1,14,0,KeyCode.I)]
    [TestCase(1,14,1,KeyCode.H)]
    [TestCase(2,16,0,KeyCode.I)]
    [TestCase(2,16,1,KeyCode.H)]
    [TestCase(2,16,2,KeyCode.T)]
    public void UpgradeAddsInspectionAndPreservesEveryOlderBinding(int version,int size,int occupied,KeyCode expected)
    {
        var original=new GameSettings {version=version,hideHints=true,reducedMotion=true};
        if(occupied>0) Assert.That(original.TryBind(BindingAction.Reload,KeyCode.I,out _,true));
        if(occupied>1) Assert.That(original.TryBind(BindingAction.Sprint,KeyCode.H,out _));
        if(version==2) Assert.That(original.TryBind(BindingAction.LeanRight,KeyCode.V,out _,true));
        if(version>=3) Assert.That(original.TryBind(BindingAction.LeanLeft,KeyCode.Alpha4,out _,true));
        string json=JsonUtility.ToJson(original);
        int first=json.IndexOf('[',json.IndexOf("\"bindings\":[",StringComparison.Ordinal))+1;
        int last=json.IndexOf(']',first);
        string[] binding=json.Substring(first,last-first).Split(',');
        string layout=json.Substring(0,first)+string.Join(",",binding,0,size)+json.Substring(last);
        var record=JsonUtility.FromJson<GameSettings>(layout);
        Assert.That(VerifiedJson.Save(SettingsPath,record,v=>v.version==version?VerifiedJson.Record.Valid:VerifiedJson.Record.Invalid,out _));
        var unchanged=File.ReadAllBytes(SettingsPath);
        Assert.That(store.TryLoad(out var loaded,out var fallback,out _));
        Assert.That(!fallback && loaded.Validate(out _) && loaded.hideHints && loaded.reducedMotion);
        Assert.That(loaded.Binding(BindingAction.Inspect),Is.EqualTo(expected));
        for(int i=0;i<size;i++)
            Assert.That(loaded.Binding((BindingAction)i),Is.EqualTo(original.Binding((BindingAction)i)));
        Assert.That(File.ReadAllBytes(SettingsPath),Is.EqualTo(unchanged));
        Assert.That(loaded.TryBind(BindingAction.Inspect,KeyCode.Mouse4,out _));
        Assert.That(store.TrySave(loaded,out _));
        Assert.That(store.TryLoad(out var restored,out _,out _));
        Assert.That(restored.Binding(BindingAction.Inspect),Is.EqualTo(KeyCode.Mouse4));
    }

    [TestCase(0,KeyCode.B)]
    [TestCase(1,KeyCode.N)]
    [TestCase(2,KeyCode.H)]
    public void VersionFiveKeepsCustomShoulderKeysAndPersistsTheNewAction(int used,KeyCode expected)
    {
        var old=new GameSettings{version=5,fieldOfView=93,hideHints=true};
        if(used>=1)Assert.That(old.TryBind(BindingAction.ToggleView,KeyCode.B,out _,true));
        if(used>=2)Assert.That(old.TryBind(BindingAction.Deploy,KeyCode.N,out _));
        string source=JsonUtility.ToJson(old);
        int end=source.IndexOf(']',source.IndexOf("\"bindings\":[",StringComparison.Ordinal));
        int comma=source.LastIndexOf(',',source.LastIndexOf(',',source.LastIndexOf(',',end)-1)-1);
        var record=JsonUtility.FromJson<GameSettings>(source.Remove(comma,end-comma));
        Assert.That(VerifiedJson.Save(SettingsPath,record,v=>v.version==5?VerifiedJson.Record.Valid:VerifiedJson.Record.Invalid,out _));
        var bytes=File.ReadAllBytes(SettingsPath);
        Assert.That(store.TryLoad(out var loaded,out bool backup,out var error),Is.True,error);
        Assert.That(backup,Is.False);
        Assert.That(loaded.version,Is.EqualTo(GameSettings.CurrentVersion));
        Assert.That(loaded.hideHints && loaded.fieldOfView==93);
        for(int i=0;i<25;i++)Assert.That(loaded.Binding((BindingAction)i),Is.EqualTo(old.Binding((BindingAction)i)));
        Assert.That(loaded.Binding(BindingAction.SwapShoulder),Is.EqualTo(expected));
        Assert.That(File.ReadAllBytes(SettingsPath),Is.EqualTo(bytes));
        Assert.That(loaded.TryBind(BindingAction.SwapShoulder,KeyCode.Escape,out _),Is.False);
        Assert.That(loaded.TryBind(BindingAction.SwapShoulder,KeyCode.Mouse4,out _));
        Assert.That(store.TrySave(loaded,out _));
        Assert.That(store.TryLoad(out var again,out _,out _));
        Assert.That(again.Binding(BindingAction.SwapShoulder),Is.EqualTo(KeyCode.Mouse4));
        Assert.That(again.Binding(BindingAction.ToggleView),Is.EqualTo(old.Binding(BindingAction.ToggleView)));
    }

    [TestCase(0,KeyCode.T)]
    [TestCase(1,KeyCode.H)]
    [TestCase(2,KeyCode.Y)]
    public void VersionSixPreservesCustomBindingsAndFindsAnUnusedGuardKey(int occupied,KeyCode expected)
    {
        var old=new GameSettings{version=6,hideHints=true,reducedMotion=true};
        if(occupied>0)Assert.That(old.TryBind(BindingAction.MoveForward,KeyCode.T,out _,true));
        if(occupied>1)Assert.That(old.TryBind(BindingAction.Reload,KeyCode.H,out _));
        string json=JsonUtility.ToJson(old);
        int last=json.IndexOf(']',json.IndexOf("\"bindings\":[",StringComparison.Ordinal));
        int comma=json.LastIndexOf(',',json.LastIndexOf(',',last)-1);
        var record=JsonUtility.FromJson<GameSettings>(json.Remove(comma,last-comma));
        Assert.That(VerifiedJson.Save(SettingsPath,record,v=>v.version==6?VerifiedJson.Record.Valid:VerifiedJson.Record.Invalid,out _));
        var bytes=File.ReadAllBytes(SettingsPath);
        Assert.That(store.TryLoad(out var loaded,out var backup,out var error),Is.True,error);
        Assert.That(backup,Is.False);
        Assert.That(loaded.version,Is.EqualTo(GameSettings.CurrentVersion));
        Assert.That(loaded.reducedMotion && loaded.hideHints);
        for(int i=0;i<26;i++)Assert.That(loaded.Binding((BindingAction)i),Is.EqualTo(old.Binding((BindingAction)i)));
        Assert.That(loaded.Binding(BindingAction.Guard),Is.EqualTo(expected));
        Assert.That(File.ReadAllBytes(SettingsPath),Is.EqualTo(bytes));
        Assert.That(loaded.TryBind(BindingAction.Guard,KeyCode.Escape,out _),Is.False);
        Assert.That(loaded.TryBind(BindingAction.Guard,KeyCode.Mouse4,out _));
        Assert.That(store.TrySave(loaded,out _));
        Assert.That(store.TryLoad(out var fresh,out _,out _));
        Assert.That(fresh.Binding(BindingAction.Guard),Is.EqualTo(KeyCode.Mouse4));
    }

    [TestCase(0,KeyCode.Alpha5)]
    [TestCase(1,KeyCode.Alpha6)]
    [TestCase(2,KeyCode.Alpha7)]
    public void VersionSevenRetainsAllPriorAssignmentsAndAddsD8(int occupied,KeyCode expected)
    {
        var old=new GameSettings {version=7,hudScale=1.22f};
        Assert.That((int)BindingAction.Maul,Is.EqualTo(27));
        Assert.That(old.Binding(BindingAction.Maul),Is.EqualTo(KeyCode.Alpha5));
        if(occupied>0)Assert.That(old.TryBind(BindingAction.Fire,KeyCode.Alpha5,out _,true));
        if(occupied>1)Assert.That(old.TryBind(BindingAction.Inspect,KeyCode.Alpha6,out _));
        string json=JsonUtility.ToJson(old);
        int last=json.IndexOf(']',json.IndexOf("\"bindings\":[",StringComparison.Ordinal));
        var comma=json.LastIndexOf(',',last);
        var saved=JsonUtility.FromJson<GameSettings>(json.Remove(comma,last-comma));
        Assert.That(VerifiedJson.Save(SettingsPath,saved,v=>v.version==7?VerifiedJson.Record.Valid:VerifiedJson.Record.Invalid,out _));
        var bytes=File.ReadAllBytes(SettingsPath);
        Assert.That(store.TryLoad(out var loaded,out var backup,out var error),Is.True,error);
        Assert.That(!backup && loaded.hudScale==old.hudScale && loaded.version==8);
        for(int i=0;i<27;i++)Assert.That(loaded.Binding((BindingAction)i),Is.EqualTo(old.Binding((BindingAction)i)));
        Assert.That(loaded.Binding(BindingAction.Maul),Is.EqualTo(expected));
        Assert.That(File.ReadAllBytes(SettingsPath),Is.EqualTo(bytes));
        Assert.That(loaded.TryBind(BindingAction.Maul,KeyCode.H,out _));
        Assert.That(store.TrySave(loaded,out _));
        Assert.That(store.TryLoad(out var user,out _,out _));
        Assert.That(user.Binding(BindingAction.Maul),Is.EqualTo(KeyCode.H));
    }

    [Test]
    public void LegacyBindingMigrationRejectsBrokenLengthsAndFutureSchemas()
    {
        var prefs=new GameSettings{version=1};
        Assert.That(prefs.UpgradeFromDisk(),Is.False);
        prefs.version=2;
        Assert.That(prefs.UpgradeFromDisk(),Is.False);
        prefs.version=5;
        Assert.That(prefs.UpgradeFromDisk(),Is.False);
        prefs.version=6;
        Assert.That(prefs.UpgradeFromDisk(),Is.False);
        prefs.version=7;
        Assert.That(prefs.UpgradeFromDisk(),Is.False);
        prefs.version=GameSettings.CurrentVersion+1;
        Assert.That(prefs.UpgradeFromDisk(),Is.False);
        Assert.That(store.TrySave(prefs,out var error),Is.False);
        Assert.That(error,Is.EqualTo("unsupported_version"));
    }

    [Test]
    public void SwapIsExplicitAndIndependentCopiesCanBeReset()
    {
        var original = new GameSettings();
        var settings = original.Clone();
        Assert.That(settings.TryGetConflict(BindingAction.Reload, KeyCode.E, out var conflict), Is.True);
        Assert.That(conflict, Is.EqualTo(BindingAction.Interact));
        Assert.That(settings.TryBind(BindingAction.Reload, KeyCode.E, out var error), Is.False);
        Assert.That(error, Is.EqualTo("binding_conflict"));
        Assert.That(settings.Binding(BindingAction.Reload), Is.EqualTo(KeyCode.R));
        Assert.That(settings.Binding(BindingAction.Interact), Is.EqualTo(KeyCode.E));
        Assert.That(settings.TryBind(BindingAction.Reload, KeyCode.E, out _, true), Is.True);
        Assert.That(settings.Binding(BindingAction.Reload), Is.EqualTo(KeyCode.E));
        Assert.That(settings.Binding(BindingAction.Interact), Is.EqualTo(KeyCode.R));
        Assert.That(original.Binding(BindingAction.Interact), Is.EqualTo(KeyCode.E));
        settings.ResetBindings();
        Assert.That(settings.Binding(BindingAction.Interact), Is.EqualTo(KeyCode.E));
    }

    [Test]
    public void EscapeCannotBeStolenEvenAfterPauseIsRebound()
    {
        var settings = new GameSettings();
        Assert.That(settings.TryBind(BindingAction.Pause, KeyCode.W, out _, true), Is.False);
        Assert.That(settings.TryBind(BindingAction.Pause, KeyCode.P, out _), Is.True);
        Assert.That(settings.TryGetConflict(BindingAction.Fire, KeyCode.Escape, out var conflict), Is.True);
        Assert.That(conflict, Is.EqualTo(BindingAction.Pause));
        Assert.That(settings.TryBind(BindingAction.Fire, KeyCode.Escape, out var error, true), Is.False);
        Assert.That(error, Is.EqualTo("escape_reserved"));
        Assert.That(settings.TryBind(BindingAction.Pause, KeyCode.None, out _), Is.False);
        Assert.That(settings.TryBind(BindingAction.Pause, (KeyCode)int.MaxValue, out _), Is.False);
        Assert.That(settings.TryBind((BindingAction)(-1), KeyCode.F, out _), Is.False);
        Assert.That(settings.Binding(BindingAction.Pause), Is.EqualTo(KeyCode.P));
        Assert.That(settings.Validate(out _), Is.True);
    }

    [Test]
    public void AllPreferencesAndBindingsSurviveReload()
    {
        var settings = new GameSettings
        {
            masterVolume = .8f, ambienceVolume = .5f, musicVolume = .2f, effectsVolume = .75f,
            invertY = true, sensitivity = 3.5f, fieldOfView = 96, hudScale = 1.25f,
            reducedMotion = true, subtitles = false, damageColor = new Color(.1f, .5f, .8f, .65f),
            qualityLevel = 0, width = 1920, height = 1080, fullscreen = true, targetFps = -1
        };
        Assert.That(settings.TryBind(BindingAction.ChangeWeapon, KeyCode.Mouse3, out _), Is.True);
        Assert.That(settings.TryBind(BindingAction.Pause, KeyCode.P, out _), Is.True);
        Assert.That(store.TrySave(settings, out _), Is.True);
        Assert.That(store.TryLoad(out var restored, out bool backup, out string error), Is.True);
        Assert.That(backup, Is.False);
        Assert.That(error, Is.Empty);
        Assert.That(JsonUtility.ToJson(restored), Is.EqualTo(JsonUtility.ToJson(settings)));
        Assert.That(restored.Binding(BindingAction.ChangeWeapon), Is.EqualTo(KeyCode.Mouse3));
        Assert.That(restored.Binding(BindingAction.Pause), Is.EqualTo(KeyCode.P));
        Assert.That(store.RootDirectory, Is.Not.EqualTo(VerifiedJson.DirectoryFor("Records")));
    }

    [Test]
    public void MissingOrCorruptSettingsYieldDefaultsAndCanRecoverFromBackup()
    {
        Assert.That(store.TryLoad(out var defaults, out bool fromBackup, out var error), Is.False);
        Assert.That(defaults.Validate(out _), Is.True);
        Assert.That(fromBackup, Is.False);
        Assert.That(error, Is.EqualTo("not_found"));
        Assert.That(Directory.Exists(store.RootDirectory), Is.False);
        defaults.fieldOfView = 74;
        Assert.That(store.TrySave(defaults, out _), Is.True);
        defaults.fieldOfView = 93;
        Assert.That(store.TrySave(defaults, out _), Is.True);
        File.WriteAllText(SettingsPath, "{}", new UTF8Encoding(false));
        Assert.That(store.TryLoad(out var copy, out fromBackup, out error), Is.True);
        Assert.That(copy.fieldOfView, Is.EqualTo(74));
        Assert.That(fromBackup, Is.True);
        File.WriteAllText(Path.ChangeExtension(SettingsPath, ".bak"), "{}", new UTF8Encoding(false));
        Assert.That(store.TryLoad(out copy, out fromBackup, out error), Is.False);
        Assert.That(error, Is.EqualTo("invalid_record"));
        Assert.That(copy.Binding(BindingAction.Pause), Is.EqualTo(KeyCode.Escape));
    }

    [TestCase("volume")]
    [TestCase("nan")]
    [TestCase("fov")]
    [TestCase("hud")]
    [TestCase("color")]
    [TestCase("quality")]
    [TestCase("resolution")]
    [TestCase("fps")]
    [TestCase("bindings")]
    public void InvalidSettingsNeverReachTheProfile(string value)
    {
        var settings = new GameSettings();
        switch (value)
        {
            case "volume": settings.effectsVolume = -1; break;
            case "nan": settings.sensitivity = float.NaN; break;
            case "fov": settings.fieldOfView = 179; break;
            case "hud": settings.hudScale = .1f; break;
            case "color": settings.damageColor.r = float.NaN; break;
            case "quality": settings.qualityLevel = -1; break;
            case "resolution": settings.height = 0; break;
            case "fps": settings.targetFps = 1; break;
            case "bindings":
                string json = JsonUtility.ToJson(settings);
                settings = JsonUtility.FromJson<GameSettings>(json.Replace("\"bindings\":[", "\"bindings\":[0,"));
                break;
        }
        Assert.That(store.TrySave(settings, out string error), Is.False);
        Assert.That(error, Is.Not.Empty);
        Assert.That(Directory.Exists(store.RootDirectory), Is.False);
    }
}

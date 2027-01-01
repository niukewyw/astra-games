using System;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;

public sealed class ProductMenuTests
{
    [TestCase(RuntimePlatform.WindowsPlayer,false,false,true)]
    [TestCase(RuntimePlatform.WindowsPlayer,true,false,false)]
    [TestCase(RuntimePlatform.WindowsPlayer,false,true,false)]
    [TestCase(RuntimePlatform.WindowsPlayer,true,true,false)]
    [TestCase(RuntimePlatform.WindowsEditor,false,false,false)]
    [TestCase(RuntimePlatform.LinuxPlayer,false,false,false)]
    public void FocusPauseOnlyRunsInOrdinaryWindowsPlay(RuntimePlatform platform,bool batch,bool automated,bool expected)
    {
        Assert.That(ProductMenuController.UsesWindowPause(platform,batch,automated),Is.EqualTo(expected));
    }

    [TestCase(true,false,"-nographics","-quit",true)]
    [TestCase(true,false,"-force-d3d11","-quit",true)]
    [TestCase(false,false,"-force-d3d11","-quit",false)]
    [TestCase(true,true,"-arenaview","-quit",false)]
    [TestCase(true,false,"-force-d3d11","-quiet",false)]
    [TestCase(true,false,"-nographics","-quitNow",false)]
    public void OnlyExplicitBatchStartupQuitsAfterTitle(bool batch,bool automated,string mode,string flag,bool expected)
    {
        var args=new[]{"IronTideExclusion.exe",mode,flag,"-logFile","startup.log"};
        Assert.That(ProductMenuController.ShouldFinishStartup(batch,automated,args),Is.EqualTo(expected));
    }

    [Test]
    public void RebindingDefersAltAndMouseUntilRelease()
    {
        foreach(var key in new[]{KeyCode.Mouse0,KeyCode.Mouse4,KeyCode.LeftAlt,KeyCode.RightAlt})
            Assert.That(ProductMenuController.BindOnRelease(key),Is.True,key.ToString());
        foreach(var key in new[]{KeyCode.Tab,KeyCode.Return,KeyCode.P,KeyCode.LeftShift})
            Assert.That(ProductMenuController.BindOnRelease(key),Is.False,key.ToString());
    }

    [Test]
    public void PackagedFontCoversChineseControlsMapsAndEquipmentOnAnOfflinePC()
    {
        var face=Resources.Load<Font>("NotoSansCJKsc-Regular");
        Assert.That(HeliosUI.CoversMenu(face));
        Assert.That(face.dynamic);
        Assert.That(HeliosUI.CoversMenu(null),Is.False);
        var glyphs=new System.Collections.Generic.SortedSet<char>("铁潮禁区↑↓←→×·—0123456789./%-+");
        foreach(var file in System.IO.Directory.EnumerateFiles(
            System.IO.Path.Combine(Application.dataPath, "Scripts"),"*.cs",System.IO.SearchOption.AllDirectories))
            foreach(var ch in System.IO.File.ReadAllText(file))
                if (ch >= '\u4e00' && ch <= '\u9fff') glyphs.Add(ch);
        Assert.That(glyphs.Count, Is.GreaterThan(400));
        var missing = new System.Text.StringBuilder();
        foreach(var ch in glyphs)
            if(!face.HasCharacter(ch)) missing.Append(ch);
        TestContext.WriteLine($"Packaged font checked {glyphs.Count} characters");
        Assert.That(missing.Length, Is.Zero, missing.ToString());
    }

    [Test]
    public void MenuPanelMatchesHeightAndDoesNotEraseTheCamera()
    {
        var panel = HeliosUI.CreatePanel(100);
        try
        {
            Assert.That(panel.themeStyleSheet, Is.Not.Null);
            Assert.That(Resources.Load<StyleSheet>("HeliosMenu"), Is.Not.Null);
            Assert.That(panel.clearColor, Is.False);
            Assert.That(panel.sortingOrder, Is.EqualTo(100f));
            Assert.That(panel.scaleMode, Is.EqualTo(PanelScaleMode.ScaleWithScreenSize));
            Assert.That(panel.referenceResolution, Is.EqualTo(new Vector2Int(1600, 900)));
            Assert.That(panel.screenMatchMode, Is.EqualTo(PanelScreenMatchMode.MatchWidthOrHeight));
            Assert.That(panel.match, Is.EqualTo(1f));
        }
        finally { UnityEngine.Object.DestroyImmediate(panel); }
    }

    [Test]
    public void AllGameplayProbesBypassTitleWithoutTreatingFileNamesAsSwitches()
    {
        foreach (var arg in new[] { "-arenaview", "-arenaprobe", "-droneprobe", "-kitprobe", "-shoulderprobe", "-combatsmoke",
            "-perfsmoke", "-menuprobe", "-navmeshsmoke", "-tacticsprobe", "-squadprobe", "-stressprobe" })
            Assert.That(ProductMenuController.IsDiagnostic(arg), Is.True, arg);
        foreach (var arg in new[] { "", "-menu", "-logFile", "-batchmode", @"C:\archive\probe", "smoke", null })
            Assert.That(ProductMenuController.IsDiagnostic(arg), Is.False, arg);
    }

    [TestCase(-1f, "00:00")]
    [TestCase(59.99f, "00:59")]
    [TestCase(60f, "01:00")]
    [TestCase(77.2f, "01:17")]
    [TestCase(3601f, "60:01")]
    public void ResultsUseWholeElapsedSeconds(float seconds, string expected)
    {
        Assert.That(ProductMenuController.FormatDuration(seconds), Is.EqualTo(expected));
    }
}

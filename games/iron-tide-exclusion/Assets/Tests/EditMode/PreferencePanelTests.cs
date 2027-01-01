using System;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;

public sealed class PreferencePanelTests
{
    [Test]
    public void SettingsStyleAndAllBindingDescriptionsArePresent()
    {
        Assert.That(Resources.Load<StyleSheet>("Preferences"), Is.Not.Null);
        foreach (BindingAction action in Enum.GetValues(typeof(BindingAction)))
            Assert.That(PreferencePanel.BindingHelp(action), Is.Not.Empty, action.ToString());
        StringAssert.Contains("D8", PreferencePanel.BindingHelp(BindingAction.Maul));
        StringAssert.Contains("R8", PreferencePanel.BindingHelp(BindingAction.Throw));
        StringAssert.Contains("Esc", PreferencePanel.BindingHelp(BindingAction.Pause));
    }

    [Test]
    public void PendingCountIncludesOtherTabsAndTracksBothSidesOfASwap()
    {
        var saved = new GameSettings();
        var draft = saved.Clone();
        Assert.That(PreferencePanel.CountChanges(saved, draft), Is.Zero);
        Assert.That(draft.TryBind(BindingAction.Fire, KeyCode.Escape, out _, true), Is.False);
        Assert.That(PreferencePanel.CountChanges(saved, draft), Is.Zero);
        var maulKey = draft.Binding(BindingAction.Maul);
        Assert.That(draft.TryBind(BindingAction.Fire, maulKey, out _, true), Is.True);
        Assert.That(PreferencePanel.CountChanges(saved, draft), Is.EqualTo(2));
        draft.musicVolume = .15f;
        Assert.That(PreferencePanel.CountChanges(saved, draft), Is.EqualTo(3));
        draft.ResetBindings();
        Assert.That(PreferencePanel.CountChanges(saved, draft), Is.EqualTo(1));
        draft.musicVolume = saved.musicVolume;
        Assert.That(PreferencePanel.CountChanges(saved, draft), Is.Zero);
        Assert.That(saved.Binding(BindingAction.Maul), Is.EqualTo(maulKey));
    }

    [Test]
    public void ResolutionCountsAsOneControlAndEverySliderUsesItsOwnStoredValue()
    {
        var saved = new GameSettings();
        var draft = saved.Clone();
        draft.width = 1024;
        draft.height = 768;
        Assert.That(PreferencePanel.CountChanges(saved, draft), Is.EqualTo(1));
        draft.qualityLevel++;
        draft.targetFps++;
        draft.fullscreen = !saved.fullscreen;
        draft.masterVolume = .1f;
        draft.effectsVolume = .2f;
        draft.ambienceVolume = .3f;
        draft.musicVolume = .4f;
        draft.sensitivity = 1.5f;
        draft.fieldOfView = 88f;
        draft.invertY = !saved.invertY;
        draft.hudScale = 1.25f;
        draft.subtitles = !saved.subtitles;
        draft.hideHints = !saved.hideHints;
        draft.reducedMotion = !saved.reducedMotion;
        draft.damageColor = Color.cyan;
        Assert.That(PreferencePanel.CountChanges(saved, draft), Is.EqualTo(16));
        Assert.That(PreferencePanel.SliderValue("master", draft), Is.EqualTo(.1f));
        Assert.That(PreferencePanel.SliderValue("effects", draft), Is.EqualTo(.2f));
        Assert.That(PreferencePanel.SliderValue("ambience", draft), Is.EqualTo(.3f));
        Assert.That(PreferencePanel.SliderValue("music", draft), Is.EqualTo(.4f));
        Assert.That(PreferencePanel.SliderValue("sensitivity", draft), Is.EqualTo(1.5f));
        Assert.That(PreferencePanel.SliderValue("fov", draft), Is.EqualTo(88f));
        Assert.That(PreferencePanel.SliderValue("scale", draft), Is.EqualTo(1.25f));
    }
}

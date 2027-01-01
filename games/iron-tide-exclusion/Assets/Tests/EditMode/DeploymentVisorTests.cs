using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;

public sealed class DeploymentVisorTests
{
    [Test]
    public void RapidDefeatsLeaveThePulseReadoutAndItsOriginalExpiryAlone()
    {
        VisorNotification message=default;
        message.Publish(.25f,1.4f);
        Assert.That(message.TryDefeat(.27f,false),Is.False);
        Assert.That(message.TryDefeat(.545f,false),Is.False);
        Assert.That(message.Expires,Is.EqualTo(1.65f).Within(.001f));
        Assert.That(message.ReservesHint(1.64f),Is.True);
        Assert.That(message.Visible(1.64f,true),Is.True);
        Assert.That(message.Visible(1.66f,false),Is.False);
    }

    [Test]
    public void ATaskReplacesDefeatImmediatelyAndRepeatedHitsCannotExtendIt()
    {
        VisorNotification message=default;
        Assert.That(message.TryDefeat(1f,false),Is.True);
        Assert.That(message.ReservesHint(1.1f),Is.False);
        Assert.That(message.Visible(1.1f,false),Is.True);
        Assert.That(message.TryDefeat(1.4f,false),Is.False);
        Assert.That(message.Expires,Is.EqualTo(2.2f).Within(.001f));
        message.Publish(1.4f,3.6f);
        Assert.That(message.Visible(2f,true),Is.True);
        Assert.That(message.TryDefeat(3f,false),Is.False);
        Assert.That(message.ReservesHint(4.99f),Is.True);
        Assert.That(message.Visible(5.01f,false),Is.False);
    }

    [Test]
    public void InteractionOrLessonDismissesDefeatWithoutReplayingIt()
    {
        VisorNotification message=default;
        Assert.That(message.TryDefeat(1f,true),Is.False);
        Assert.That(message.Visible(1.01f,false),Is.False);
        Assert.That(message.TryDefeat(1.5f,false),Is.True);
        Assert.That(message.Visible(1.6f,true),Is.False);
        Assert.That(message.Visible(1.7f,false),Is.False);
        Assert.That(message.TryDefeat(2f,false),Is.True);
    }

    [TestCase(1.25f)]
    [TestCase(2.25f)]
    [TestCase(2.5f)]
    [TestCase(7f)]
    public void DisplayUsesOnlyRealRemainingProtectionAndNeverRestartsOnItsOwn(float duration)
    {
        var health=new VisualElement();
        var view=new VisorProtection(health);
        var node=health.Q("deployment-protection");
        Assert.That(node.style.display.value,Is.EqualTo(DisplayStyle.None));
        view.Refresh(duration,false);
        int full=view.Fill;
        Assert.That(node.style.display.value,Is.EqualTo(DisplayStyle.Flex));
        Assert.That(full,Is.EqualTo(node.style.width.value.value));
        view.Refresh(duration*.5f,false);
        Assert.That(view.Fill,Is.EqualTo(full/2));
        view.Refresh(.1f,false);
        Assert.That(node.style.opacity.value,Is.InRange(.5f,.99f));
        view.Refresh(0,false);
        Assert.That(node.style.display.value,Is.EqualTo(DisplayStyle.None));
        foreach(float value in new[]{-1f,float.NaN,float.PositiveInfinity})
        {
            view.Refresh(value,false);
            Assert.That(view.Fill,Is.Zero);
        }
        view.Refresh(2.5f,true);
        Assert.That(view.Fill,Is.EqualTo(full));
        view.Refresh(.1f,true);
        Assert.That(view.Fill,Is.EqualTo(full/4));
        Assert.That(node.style.opacity.value,Is.EqualTo(1f));
        view.Refresh(0,true);
        Assert.That(node.style.display.value,Is.EqualTo(DisplayStyle.None));
    }

    [TestCase(1200f,.75f)]
    [TestCase(1200f,1.5f)]
    [TestCase(1600f,1f)]
    [TestCase(1600f,1.5f)]
    [TestCase(2200f,1.5f)]
    public void ShieldFitsAboveTheHealthSegmentsClearOfKeysAndCaptions(float width,float scale)
    {
        // The visor matches screen height to 900 units, including 960x540.
        var health=new VisualElement();
        var view=new VisorProtection(health);
        view.Refresh(2.25f,false);
        var node=health.Q("deployment-protection");
        Assert.That(node.parent,Is.SameAs(health));
        var text=node.Q<Label>();
        Assert.That(text.text,Is.EqualTo("保护中"));
        Assert.That(text.style.width.value.value,Is.GreaterThanOrEqualTo(text.text.Length*text.style.fontSize.value.value));
        float x=node.style.left.value.value,y=node.style.top.value.value;
        float w=node.style.width.value.value,h=node.style.height.value.value;
        Assert.That(x,Is.GreaterThan(34+105));
        Assert.That(x+w,Is.LessThanOrEqualTo(218));
        Assert.That(y+h,Is.LessThan(52));
        var badge=new Rect(46+x*scale,900-38+(y-74)*scale,w*scale,h*scale);
        Assert.That(badge.xMax,Is.LessThan(40+249*scale));
        float left=width*.5f-187;
        float baseline=900-new EquipmentLayout(width,scale).CaptionOffset;
        Assert.That(badge.Overlaps(new Rect(left,baseline,374,38)),Is.False);
        Assert.That(badge.Overlaps(new Rect(left,900-188,374,38)),Is.False);
    }
}

using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;

public sealed class PeripheralCaptionTests
{
    private VisorWarnings warnings;

    [SetUp]
    public void Open() => warnings = new VisorWarnings(new VisualElement());

    private static Vector3 Direction(float yaw,float pitch=0f)
        => Quaternion.Euler(pitch,yaw,0f)*Vector3.forward;

    private string Read(float degrees,int token=1,bool locked=false,EnemyType type=EnemyType.Guardian)
    {
        warnings.RefreshPeripheral(Vector3.forward,Direction(degrees),token,type,locked);
        return warnings.Caption;
    }

    [TestCase(EnemyType.Scout,"侦察机")]
    [TestCase(EnemyType.Guardian,"重装守卫")]
    public void ARearChargeGivesTheOrderOfActionsAndLockLeadsWithTheUrgentVerb(EnemyType type,string actor)
    {
        Assert.That(Read(180f,7,false,type),Is.EqualTo("先横移再转身 · 身后"+actor+"蓄力"));
        Assert.That(Read(-179f,7,true,type),Is.EqualTo("立即横移 · 身后"+actor+"锁定"));
    }

    [TestCase(90f,"右侧")]
    [TestCase(-90f,"左侧")]
    [TestCase(-119f,"左后")]
    [TestCase(119f,"右后")]
    public void AShotFromTheSideCallsForForeAndAftMovement(float angle,string sector)
    {
        Assert.That(Read(angle),Is.EqualTo("前后移动 · "+sector+"重装守卫蓄力"));
        Assert.That(Read(angle,1,true),Is.EqualTo("前后移动 · "+sector+"重装守卫锁定"));
    }

    [TestCase(-82f,65f)]
    [TestCase(82f,-65f)]
    public void LookingUpOrDownDoesNotChangeTheHorizontalDodgeAxis(float pitch,float elevation)
    {
        int sector=warnings.RefreshPeripheral(Direction(273f,pitch),Direction(63f,elevation),
            5,EnemyType.Guardian,false);
        Assert.That(sector,Is.EqualTo(3));
        Assert.That(warnings.Caption,Is.EqualTo("先横移再转身 · 右后重装守卫蓄力"));
    }

    [TestCase(1f)]
    [TestCase(-1f)]
    public void SmallAimCorrectionsDoNotReverseTheInstructionButTurningDoes(float sign)
    {
        string first=Read(sign*44);
        StringAssert.StartsWith("横移",first);
        Assert.That(Read(sign*47),Is.SameAs(first));
        StringAssert.StartsWith("前后移动",Read(sign*49));
        StringAssert.StartsWith("前后移动",Read(sign*43));
        StringAssert.StartsWith("横移",Read(sign*41));
        StringAssert.StartsWith("先横移再转身",Read(sign*147));
        StringAssert.StartsWith("前后移动",Read(sign*85,1,true));
    }

    [Test]
    public void ANewAttackOrInterveningFrontCueForgetsThePreviousAxis()
    {
        StringAssert.StartsWith("横移",Read(43f));
        StringAssert.StartsWith("横移",Read(46f));
        StringAssert.StartsWith("前后移动",Read(46f,2));
        warnings.RefreshCaption(0,-1,1,EnemyType.Guardian,false);
        Assert.That(warnings.Caption,Is.EqualTo("前方  重装守卫蓄力 · 横移躲避"));
        StringAssert.StartsWith("横移",Read(44f,2));
    }

    [Test]
    public void ZoomingAnUnmovedThreatOutOfTheFramePreservesItsBearingAndLock()
    {
        var host=new GameObject("Peripheral sight fixture");
        try
        {
            var camera=host.AddComponent<Camera>();
            camera.enabled=false;
            camera.aspect=16f/9f;
            var source=Direction(44f)*8f;
            SentinelFireWarning At(float fov,float elapsed)
            {
                camera.fieldOfView=fov;
                return new SentinelFireWarning(null,8,EnemyType.Guardian,camera,source,.68f,elapsed,0f,.2f);
            }
            var wide=At(70f,.21f);
            var sight=At(40f,.53f);
            Assert.IsFalse(wide.Offscreen);
            Assert.IsTrue(sight.Offscreen && sight.AimLocked);
            int sector=warnings.RefreshPeripheral(camera.transform.forward,sight.Direction,sight.Sequence,sight.Type,sight.AimLocked);
            Assert.That(warnings.Caption,Is.EqualTo("立即横移 · 右前重装守卫锁定"));
            var released=At(70f,.54f);
            Assert.IsFalse(released.Offscreen);
            warnings.RefreshCaption(sector,-1,1,released.Type,released.AimLocked);
            Assert.That(warnings.Caption,Is.EqualTo("右前  重装守卫锁定 · 横移躲避"));
        }
        finally { Object.DestroyImmediate(host); }
    }

    [Test]
    public void CrossfireTakesPriorityAndTheLastCaptionExpiresWithTheWarning()
    {
        Read(179f);
        warnings.RefreshCaption(3,6,2,EnemyType.Guardian,true);
        Assert.That(warnings.Caption,Does.Contain("右后锁定").And.Contain("找掩体"));
        StringAssert.DoesNotContain("横移",warnings.Caption);
        warnings.Refresh(null,null,1200,900);
        Assert.That(warnings.Caption,Is.Empty);
        Assert.That(warnings.Offscreen,Is.Zero);
    }

    [Test]
    public void BearingLabelsStayStillNearTheBoundaryAndChangeOnTheSameFrameAsALargeTurn()
    {
        string side=Read(67.8f);
        StringAssert.Contains("右侧",side);
        Assert.That(Read(65.2f),Is.SameAs(side));
        StringAssert.Contains("右前",Read(63.8f));
        StringAssert.Contains("左侧",Read(-90f));
    }

    [Test]
    public void EverySinglePeripheralCaptionFitsTheExistingNoWrapSubtitleBox()
    {
        // HUDController reserves 360 panel units for the 17-unit subtitle.
        // Budget a full em for every character, including spaces and dot.
        foreach(var type in new[]{EnemyType.Guardian,EnemyType.Scout})
            foreach(bool locked in new[]{false,true})
                for(int angle=-180;angle<180;angle+=5)
                    Assert.That(17*Read(angle,1,locked,type).Length,Is.LessThanOrEqualTo(360));
    }
}

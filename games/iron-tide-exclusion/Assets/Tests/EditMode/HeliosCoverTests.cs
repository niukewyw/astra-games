using NUnit.Framework;
using UnityEngine;

public sealed class HeliosCoverTests
{
    [TestCase("NorthCover", -7f, 8.5f, 180f, "FND_Ochre")]
    [TestCase("SouthCover", 7f, -6.5f, 0f, "FND_Carbon")]
    [TestCase("WestCover", -11.5f, -1.5f, 90f, "FND_Ember")]
    [TestCase("EastCover", 11.5f, 5f, -90f, "FND_Verdigris")]
    public void ReplaceablePanelsFitTheOriginalSolidAndKeepTheWarningPaint(
        string id, float x, float z, float yaw, string colour)
    {
        var deck = Resources.Load<HeliosStation>("Station/HeliosDeck");
        Assert.That(deck, Is.Not.Null);
        var body = System.Array.Find(deck.GetComponentsInChildren<BoxCollider>(true), c => c.name == id);
        Assert.That(body, Is.Not.Null);
        var anchor = body.transform;
        Assert.That(anchor.gameObject.layer, Is.EqualTo(RuntimeNavMeshBuilder.GeometryLayer));
        Assert.That(body.enabled && !body.isTrigger, Is.True);
        Assert.That(body.GetComponentsInChildren<Collider>(true), Has.Length.EqualTo(1));
        Assert.That(anchor.localPosition, Is.EqualTo(new Vector3(x, 0, z)));
        Assert.That(Quaternion.Angle(anchor.localRotation, Quaternion.Euler(0, yaw, 0)), Is.LessThan(.1f));
        Assert.That(anchor.localScale, Is.EqualTo(Vector3.one));
        Assert.That(body.center, Is.EqualTo(new Vector3(0, .9f, 0)));
        Assert.That(body.size, Is.EqualTo(new Vector3(5.5f, 2, 1)));

        var renderers = body.GetComponentsInChildren<MeshRenderer>(true);
        Assert.That(renderers, Has.Length.EqualTo(7));
        void Finish(string part, string finish)
        {
            var piece = System.Array.Find(renderers, r => r.name == "FoundryCover_" + part);
            Assert.That(piece, Is.Not.Null, part);
            Assert.That(piece.sharedMaterial.name, Is.EqualTo(finish), part);
        }
        Finish("Enamel", "FND_Ash");
        Finish("Amber", "FND_Ochre");
        Finish("Ember", colour);

        // Combine each local mesh in the collider frame, including the FBX
        // axis conversion. The full assembly must still fill the same box.
        var art = new Bounds(body.center, Vector3.zero);
        foreach (var piece in renderers)
        {
            var bounds = piece.GetComponent<MeshFilter>().sharedMesh.bounds;
            var matrix = anchor.worldToLocalMatrix * piece.transform.localToWorldMatrix;
            for (int i = 0; i < 8; i++)
            {
                var side = new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1);
                art.Encapsulate(matrix.MultiplyPoint3x4(bounds.center + Vector3.Scale(bounds.extents, side)));
            }
        }
        Assert.That(Vector3.Distance(art.center, body.center), Is.LessThan(.001f));
        Assert.That(Vector3.Distance(art.size, body.size), Is.LessThan(.001f));
    }

    [Test]
    public void CladdingProtectsTheShoulderLensWithoutClosingEitherNorthernOpening()
    {
        var station=Object.Instantiate(Resources.Load<HeliosStation>("Station/HeliosDeck"));
        try
        {
            var faces=HeliosStation.Survey(station.transform);
            Assert.That(faces.Length,Is.GreaterThanOrEqualTo(20));
            float Limit(Vector3 eye,Vector3 ray,float length)=>HeliosStation.Limit(faces,eye,ray,length,.117f);
            foreach(int sign in new[]{-1,1})
            {
                var eye=new Vector3(-6,1.635f,-10.5f);
                var boom=OperatorCamera.Boom(Quaternion.Euler(4.3f,0,0),64,0,1.62f,sign);
                var distance=Limit(eye,boom,boom.magnitude);
                var at=eye+boom.normalized*distance;
                Assert.That(distance,Is.GreaterThan(1.68f));
                Assert.That(at.z,Is.GreaterThan(-12.56f));
                var through=new Vector3(sign*15,1.67f,10);
                Assert.That(Limit(through,Vector3.forward,7),Is.EqualTo(7));
                Assert.That(Limit(through+Vector3.forward*7,Vector3.back,7),Is.EqualTo(7));
                var side=new Vector3(sign*15,1.33f,6.83f);
                Assert.That(Limit(side,Vector3.right*sign,5),Is.InRange(2.1f,2.66f));
            }
        }
        finally {Object.DestroyImmediate(station.gameObject);}
    }

    [Test]
    public void TrimClearanceAccountsForLensRadiusAndTestsTheFullShoulderCrossing()
    {
        var panels=new[]{new Bounds(new Vector3(.07f,0,0),new Vector3(.1f,.98f,.08f))};
        float Limit(Vector3 p)=>HeliosStation.Limit(panels,p,Vector3.right,2,.11f);
        Assert.That(Limit(Vector3.zero),Is.Zero);
        Assert.That(Limit(Vector3.left),Is.InRange(.89f,.91f));
        Assert.That(Limit(Vector3.left+Vector3.forward*.145f),Is.InRange(.89f,.91f));
        Assert.That(Limit(Vector3.left+Vector3.forward*.16f),Is.EqualTo(2));
        Assert.That(Limit(Vector3.right),Is.EqualTo(2));
        Assert.That(Limit(new Vector3(-6,0,0)),Is.EqualTo(2));
    }
}

using System.Numerics;
using Content.Client._Sich.SmartGun.Optics;
using NUnit.Framework;
using Robust.Shared.Maths;

namespace Content.Tests._Sich;

[TestFixture]
public sealed class SmartGunOpticsTest
{
    // A 15-tile view letterboxed inside a 1000 x 800 control.
    [TestCase(500, 400, 0)]
    [TestCase(500, 99, 0)]
    [TestCase(1000, 400, 0)]
    [TestCase(500, 700, 0)]
    [TestCase(300, 400, 0)]
    [TestCase(200, 400, 1.5)]
    [TestCase(799, 400, 1.5)]
    [TestCase(500, 220, 1.5)]
    [TestCase(500, 579, 1.5)]
    [TestCase(200, 220, 1.5)]
    [TestCase(100, 400, 3)]
    [TestCase(899, 400, 3)]
    [TestCase(500, 160, 3)]
    [TestCase(500, 639, 3)]
    [TestCase(0, 400, 3)]
    [TestCase(999, 400, 3)]
    [TestCase(500, 100, 3)]
    [TestCase(500, 699, 3)]
    public void ZoomFollowsDepthFromNearestVisibleEdge(int x, int y, double expectedTiles)
    {
        Assert.That(ExtraTiles(x, y), Is.EqualTo(expectedTiles).Within(0.0001));
    }

    [Test]
    public void CrossingTheOldThresholdDoesNotSkipAimDistances()
    {
        var previous = 0f;
        for (var x = 300; x >= 0; x--)
        {
            var tiles = ExtraTiles(x, 400);
            Assert.That(tiles, Is.GreaterThanOrEqualTo(previous));
            Assert.That(tiles - previous, Is.LessThan(0.023f));
            previous = tiles;
        }
    }

    [Test]
    public void WiderBandStartsSoonerAndKeepsTheSameMaximum()
    {
        Assert.That(ExtraTiles(200, 400, 10), Is.Zero);
        Assert.That(ExtraTiles(260, 400, 40), Is.EqualTo(1.5f).Within(0.0001));
        Assert.That(ExtraTiles(0, 400, 10), Is.EqualTo(ExtraTiles(0, 400, 40)));
        Assert.That(ExtraTiles(140, 400, 0), Is.EqualTo(ExtraTiles(140, 400, 10)).Within(0.0001));
        Assert.That(ExtraTiles(260, 400, 100), Is.EqualTo(ExtraTiles(260, 400, 40)).Within(0.0001));
    }

    private static float ExtraTiles(int x, int y, int band = 25)
    {
        var zoom = SichSmartGunOpticsClientSystem.GetEdgeZoom(Vector2.One, new Vector2(x, y),
            new UIBox2i(0, 100, 1000, 700), new Vector2i(1000, 800), 480, 3, band);
        Assert.That(zoom.X, Is.EqualTo(zoom.Y));
        return (zoom.Y - 1) * 15 / 2;
    }

    [Test]
    public void ClippedViewportAndCustomZoomKeepThreeTilesAtEachEdge()
    {
        var initial = new Vector2(1.5f, 2);
        var zoom = SichSmartGunOpticsClientSystem.GetEdgeZoom(initial, new Vector2(500, 0),
            new UIBox2i(0, -100, 1000, 700), new Vector2i(1000, 600), 480, 3, 25);
        Assert.That((zoom.Y - initial.Y) * 15 * 0.75f / 2, Is.EqualTo(3).Within(0.0001));
        Assert.That(zoom.X / zoom.Y, Is.EqualTo(initial.X / initial.Y).Within(0.0001));
    }
}

using Cronk.Core.Art;
using Cronk.Core.Life;
using Cronk.Pack;
using SkiaSharp;

namespace Cronk.Core.Tests.Life;

/// <summary>
/// The berry he plays with in his berry routines: the berry half of tests/motion/main.swift's
/// <c>routineChecks</c> (main.swift:262-307), plus the drawing data the render pass will need.
/// </summary>
public class IdleBerryTests
{
    static readonly IReadOnlyDictionary<string, ClipInfo> Clips = ClipManifest.Load(RepoArt.Folder);

    static int Sample(string name, int beat) => Clips[name].Routine!.SampleAt(beat);

    [Fact] public void TheWallBallReboundsOffTheEdgeOfHisWindow()
    {
        // Two wall rebounds: the berry touches the edge of his window at full impact, and leaves and
        // lands in his hand. At every size, facing either way.
        var spec = Clips["Life_WallBall"];
        foreach (var size in new[] { 0.7, 1, 1.5 })
        {
            var picture = new RectD(25 * size, -4 * size, 194 * size, 194 * size);
            var perch = new RectD(0, 0, 244 * size, 224 * size);
            foreach (var mirror in new[] { true, false })
            {
                IdleBerry Berry(int f) =>
                    IdleBerry.Sample("Life_WallBall", spec, Sample("Life_WallBall", f), picture, perch, mirror)!.Value;
                foreach (var (start, end) in new[] { (32, 69), (96, 133) })
                {
                    var wall = Enumerable.Range(start, end - start + 1).Select(Berry).MaxBy(b => b.Impact);
                    Assert.True(wall.Impact > 0.999, $"full impact ({wall.Impact}) at {size}, mirrored {mirror}");
                    var reach = mirror ? wall.Center.X : perch.MaxX - wall.Center.X;
                    Assert.True(Math.Abs(reach - wall.Radius * wall.SquashX) < 1.1, $"touches the edge ({reach})");
                    foreach (var f in new[] { start, end })
                    {
                        var uv = spec.Routine!.Sockets![Sample("Life_WallBall", f)];
                        var hand = new PointD(picture.MinX + (mirror ? 1 - uv[0] : uv[0]) * picture.Width,
                                              picture.MinY + uv[1] * picture.Height);
                        Assert.True((Berry(f).Center - hand).Length < Berry(f).Radius, $"in his hand at beat {f}");
                    }
                }
            }
        }
    }

    [Fact] public void TheBalancedBerryRestsOnHisSnout()
    {
        // A painted nostril rolls down the face as the head banks. The berry's underside must stay on
        // the actual rendered silhouette through the wobble.
        var balanced = Clips["Life_NoseBalance"];
        using var sheet = SKBitmap.Decode(Path.Combine(RepoArt.Folder, "Life_NoseBalance.webp"));
        int side = balanced.Side, first = Sample("Life_NoseBalance", 49), last = Sample("Life_NoseBalance", 106);
        double width = side;
        var rect = new RectD(0, 0, width, width);
        var checkedFrames = 0;
        foreach (var (tile, frame) in SheetSlicer.Tiles(sheet, side, balanced.Columns, balanced.Frames).Select((t, i) => (t, i)))
        {
            if (frame < first) continue;
            if (frame > last) break;
            foreach (var mirror in new[] { false, true })
            {
                var berry = IdleBerry.Sample("Life_NoseBalance", balanced, frame, rect, rect, mirror)!.Value;
                var x = (int)Math.Round((mirror ? width - berry.Center.X : berry.Center.X) * (width - 1) / width,
                    MidpointRounding.AwayFromZero);
                var top = Enumerable.Range(0, side).First(y => tile[y * side * 4 + 4 * x + 3] > 76);
                var gap = berry.Center.Y - berry.Radius - (width - top);
                Assert.True(Math.Abs(gap) < 2, $"frame {frame}, mirrored {mirror}: {gap:F2} px off his snout");
            }
            checkedFrames++;
        }
        Assert.Equal(last - first + 1, checkedFrames);
    }

    [Fact] public void HisPadsArePaintedOverTheBerryOnlyWithinReach()
    {
        // The paint-over uses the curled pads only while the fruit is within reach.
        var picture = DesignSpace.PetPicture;
        foreach (var (name, held, away) in new[] { ("Life_WallBall", 18, 51), ("Life_SkyToss", 25, 70),
                                                    ("Life_Dribble", 56, 74), ("Life_NoseBalance", 13, 82) })
        {
            var routine = Clips[name].Routine!;
            var rims = routine.BerryRim;
            Assert.NotNull(rims);
            Assert.True(rims.Count == Clips[name].Frames && rims[Sample(name, away)].Length == 0, $"{name}: no pads away");
            Assert.Empty(IdleBerry.Pads(routine, Sample(name, away), picture, mirrored: false));
            var fingers = rims[Sample(name, held)];
            Assert.Equal(3, fingers.Length);
            Assert.All(fingers, f => Assert.True(f.Length >= 6 && f.Length % 2 == 0 && f.All(v => v is >= 0 and <= 1)));
            foreach (var mirror in new[] { false, true })
            {
                var pads = IdleBerry.Pads(routine, Sample(name, held), picture, mirror);
                Assert.Equal(3, pads.Count);
                for (var i = 0; i < 3; i++)
                {
                    Assert.Equal(fingers[i].Length / 2, pads[i].Count);
                    var u = mirror ? 1 - fingers[i][0] : fingers[i][0];
                    Assert.Equal(new PointD(picture.MinX + u * picture.Width, picture.MinY + fingers[i][1] * picture.Height), pads[i][0]);
                }
            }
        }
    }

    [Fact] public void PadsSkipBrokenPolygonsAndFramesOutOfRange()
    {
        var routine = new RoutineInfo("t", "Berry play", false)
        {
            BerryRim = [[[0, 0, 1, 0, 1, 1], [0, 0, 1, 0, 1], [0, 0, 1, 0]]],
        };
        var picture = new RectD(10, 20, 100, 100);
        var pad = Assert.Single(IdleBerry.Pads(routine, 0, picture, mirrored: false));
        Assert.Equal([new PointD(10, 20), new PointD(110, 20), new PointD(110, 120)], pad);
        Assert.Empty(IdleBerry.Pads(routine, 1, picture, mirrored: false));
        Assert.Empty(IdleBerry.Pads(routine, -1, picture, mirrored: false));
        Assert.Empty(IdleBerry.Pads(null, 0, picture, mirrored: false));
    }

    [Fact] public void OnlyTheFourBerryRoutinesHoldABerry()
    {
        var picture = DesignSpace.PetPicture;
        var perch = new RectD(0, 0, DesignSpace.Design.Width, DesignSpace.Design.Height);
        Assert.Null(IdleBerry.Sample("Life_Hello", Clips["Life_Hello"], 100, picture, perch, mirrored: false));
        // A berry clip's sockets under another name: not one of the four, no berry.
        Assert.Null(IdleBerry.Sample("Life_Other", Clips["Life_SkyToss"], 30, picture, perch, mirrored: false));
        // Before beat 4 the berry hasn't appeared yet; past the last socket there is none.
        Assert.Null(IdleBerry.Sample("Life_SkyToss", Clips["Life_SkyToss"], 0, picture, perch, mirrored: false));
        Assert.Null(IdleBerry.Sample("Life_SkyToss", Clips["Life_SkyToss"], Clips["Life_SkyToss"].Frames, picture, perch, mirrored: false));
    }

    [Fact] public void TheHeldBerryGrowsInAtHisPaw()
    {
        // IdleLife.swift:115-126: held at his paw socket, nudged 1.3 forward and 0.64 r up, growing in from beat 4.
        var info = Clips["Life_SkyToss"];
        var picture = DesignSpace.PetPicture;
        var perch = new RectD(0, 0, DesignSpace.Design.Width, DesignSpace.Design.Height);
        const int frame = 8;
        var beat = info.Routine!.BeatAt(frame);
        var show = Easing.Smooth((beat - 4) / 8);
        var uv = info.Routine.Sockets![frame];
        foreach (var mirror in new[] { false, true })
        {
            var berry = IdleBerry.Sample("Life_SkyToss", info, frame, picture, perch, mirror)!.Value;
            Assert.Equal(6.2 * show, berry.Radius, 9);
            var x = picture.MinX + (mirror ? 1 - uv[0] : uv[0]) * picture.Width + (mirror ? -1.3 : 1.3);
            Assert.Equal(x, berry.Center.X, 9);
            Assert.Equal(picture.MinY + uv[1] * picture.Height + 6.2 * 0.64, berry.Center.Y, 9);
            Assert.Equal(0, berry.Spin);
            Assert.Equal((1.0, 1.0, 0.0), (berry.SquashX, berry.SquashY, berry.Impact));
        }
    }

    [Fact] public void ImpactStreaksShowOnlyOnAHardHit()
    {
        // IdleLife.swift:199-205: two streaks above and below, in the berry's own squashed space.
        var hit = new IdleBerry(new PointD(0, 0), Radius: 10, Spin: 0, Impact: 0.5);
        Assert.True(hit.HasImpactStreaks);
        var streaks = hit.ImpactStreaks();
        Assert.Equal(2, streaks.Count);
        Assert.Equal((new PointD(0, -14.8), new PointD(0, -18.6)), (Round(streaks[0].From), Round(streaks[0].To)));
        Assert.Equal((new PointD(0, 14.8), new PointD(0, 18.6)), (Round(streaks[1].From), Round(streaks[1].To)));
        Assert.Equal(2.1, hit.StreakWidth, 9);
        Assert.Equal(0xa78853, IdleBerry.StreakRgb);
        var glancing = hit with { Impact = 0.16 };
        Assert.False(glancing.HasImpactStreaks);
        Assert.Empty(glancing.ImpactStreaks());
    }

    [Fact] public void ThePadClipFollowsTheSquash()
    {
        // IdleLife.swift:179-180: the plate's square (1.31 r), squashed with the berry.
        var berry = new IdleBerry(new PointD(100, 50), Radius: 10, Spin: 0, SquashX: 0.5, SquashY: 2);
        var clip = berry.PadClip;
        Assert.Equal(93.45, clip.X, 9);
        Assert.Equal(23.8, clip.Y, 9);
        Assert.Equal(13.1, clip.Width, 9);
        Assert.Equal(52.4, clip.Height, 9);
    }

    static PointD Round(PointD p) => new(Math.Round(p.X, 9), Math.Round(p.Y, 9));
}

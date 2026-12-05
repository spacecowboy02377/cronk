using Cronk.Core.Art;
using Cronk.Core.Motion;

namespace Cronk.Core.Tests.Motion;

public class DeskMotionTests
{
    private static readonly IReadOnlyDictionary<string, ClipInfo> Clips = ClipManifest.Load(RepoArt.Folder);

    // tests/motion/main.swift:470-472 (squishChecks): squashed at the press, a small stretch back,
    // still again within half a second.
    [Fact] public void APatSquishesAtOnceReboundsAndSettles()
    {
        Assert.True(DeskMotion.Squish(-1) == new SizeD(1, 1) && DeskMotion.Squish(0.5) == new SizeD(1, 1));
        var hit = DeskMotion.Squish(0);
        Assert.True(hit.Height < 0.9 && hit.Width > 1.04);
        // Swift's stride(from:0.05,to:0.4,by:0.01): 0.05 + i × 0.01 while below 0.4.
        var ages = Enumerable.Range(0, 100).Select(i => 0.05 + i * 0.01).TakeWhile(t => t < 0.4).ToList();
        Assert.Equal(35, ages.Count);
        Assert.Contains(ages, t => DeskMotion.Squish(t).Height > 1.01);   // the rebound
    }

    [Fact] public void TheSquishIsFourteenPercentAtThePress()
    {
        var hit = DeskMotion.Squish(0);
        Assert.Equal(1 - 0.14, hit.Height, 12);
        Assert.Equal(1 + 0.55 * 0.14, hit.Width, 12);
        // Half-way through the fade-out (t = 0.45) the wave is halved.
        var s = 0.14 * Math.Exp(-0.45 / 0.13) * Math.Cos(2 * Math.PI * 0.45 / 0.32) * 0.5;
        Assert.Equal(1 - s, DeskMotion.Squish(0.45).Height, 12);
        Assert.Equal(new SizeD(1, 1), DeskMotion.Squish(double.NegativeInfinity));
    }

    [Fact] public void LipPlacesTheMouthKeyInTheRectAndMirrorsIt()
    {
        var hop = Clips["Berry_Hop"];
        var key = hop.Mouth![0];
        var rect = DesignSpace.PetPicture;
        Assert.Equal(new PointD(rect.MinX + key[0] * rect.Width, rect.MinY + key[1] * rect.Height), DeskMotion.Lip(hop, 0, rect, false));
        Assert.Equal(new PointD(rect.MinX + (1 - key[0]) * rect.Width, rect.MinY + key[1] * rect.Height), DeskMotion.Lip(hop, 0, rect, true));
        // Frames clamp to the keys.
        Assert.Equal(DeskMotion.Lip(hop, 0, rect, false), DeskMotion.Lip(hop, -4, rect, false));
        Assert.Equal(DeskMotion.Lip(hop, hop.Mouth.Count - 1, rect, false), DeskMotion.Lip(hop, 9999, rect, false));
    }

    [Fact] public void LipNeedsAMouth() =>
        Assert.Throws<InvalidOperationException>(() => DeskMotion.Lip(Clips["Desk_Idle"], 0, DesignSpace.PetPicture, false));

    private static readonly RectD Standing = new(72, 9, 99, 10);
    private static readonly RectD Resting = Standing.InsetBy((99 - 194 * 0.82) / 2, (10 - 194 * 0.035) / 2);

    [Fact] public void MostClipsKeepTheStandingShadow()
    {
        Assert.Equal(Standing, DeskMotion.GroundShadow(Standing, DesignSpace.PetPicture, "Desk_Idle", 40));
        Assert.Equal(Standing, DeskMotion.GroundShadow(Standing, DesignSpace.PetPicture, "Sleep_Down", 0));
        Assert.Equal(Standing, DeskMotion.GroundShadow(Standing, DesignSpace.PetPicture, "Sleep_Up", 46));
        Assert.Equal(Standing, DeskMotion.GroundShadow(Standing, DesignSpace.PetPicture, "Life_Backpedal", 94));
    }

    [Fact] public void LyingDownSpreadsTheShadowFlat()
    {
        var picture = DesignSpace.PetPicture;
        var flat = DeskMotion.GroundShadow(Standing, picture, "Sleep_Back", 0);
        Assert.Equal(Resting, flat);
        Assert.Equal(194 * 0.82, flat.Width, 9);
        Assert.Equal(194 * 0.035, flat.Height, 9);
        Assert.Equal(Standing.MidX, flat.MidX, 9);
        Assert.Equal(Resting, DeskMotion.GroundShadow(Standing, picture, "Sleep_Down", 72));
        Assert.Equal(Resting, DeskMotion.GroundShadow(Standing, picture, "Sleep_Up", 10));
        // Half-way down: smooth(0.5) = 0.5.
        var half = DeskMotion.GroundShadow(Standing, picture, "Sleep_Down", 48);
        Assert.Equal((Standing.Width + Resting.Width) / 2, half.Width, 9);
        // The floor detective lies three-quarters flat.
        var detective = DeskMotion.GroundShadow(Standing, picture, "Life_FloorDetective", 110);
        Assert.Equal(Standing.Width + (Resting.Width - Standing.Width) * 0.76, detective.Width, 9);
    }

    [Fact] public void AHiccupHopShrinksTheShadow()
    {
        // Frame 144: smooth(0.5) × (1 − smooth(−5/13)) = 0.5.
        var hop = DeskMotion.GroundShadow(Standing, DesignSpace.PetPicture, "Life_Hiccups", 144);
        Assert.Equal(Standing.InsetBy(99 * 0.12 * 0.5, 10 * 0.11 * 0.5), hop);
        Assert.Equal(Standing, DeskMotion.GroundShadow(Standing, DesignSpace.PetPicture, "Life_Hiccups", 100));
    }

    [Fact] public void TheShadowFollowsTheRoutinesSourceBeat()
    {
        var routine = new RoutineInfo("Test", "Quiet", false) { Beats = [0, 72] };
        Assert.Equal(Resting, DeskMotion.GroundShadow(Standing, DesignSpace.PetPicture, "Sleep_Down", 1, routine));
        Assert.Equal(Standing, DeskMotion.GroundShadow(Standing, DesignSpace.PetPicture, "Sleep_Down", 0, routine));
    }

    [Fact] public void TheMarchRowMatchesThePolishBake()
    {
        Assert.Equal((0, 2, 4, 6, 7, 8, 10, 12, 13, 14, 16, 18, 19),
            (MarchRow.Nose, MarchRow.Crown, MarchRow.Centre, MarchRow.Vein, MarchRow.Huff, MarchRow.SoleR, MarchRow.SoleL,
             MarchRow.StompAge, MarchRow.StompFoot, MarchRow.NoteLeft, MarchRow.NoteRight, MarchRow.SlamAge, MarchRow.Count));
        var march = Clips["Life_SignMarch"];
        Assert.All(march.Routine!.Accent!, row => Assert.Equal(MarchRow.Count, row.Length));
    }
}

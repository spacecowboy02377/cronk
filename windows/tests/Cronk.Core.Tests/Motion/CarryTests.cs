using System.Buffers.Binary;
using Cronk.Core.Motion;

namespace Cronk.Core.Tests.Motion;

/// <summary>
/// The carry (Sources/BellyDrag.swift) on the packed art: tests/motion/main.swift's gestures() checks that
/// need no PetView, and the drop.
/// </summary>
[Collection(nameof(PackedArt))]
public class CarryTests(PackedArt packed)
{
    private static readonly PointD Still = new(0, 0);
    private CarryArt Art => MotionArt.For(packed);

    private CarrySurface Surface(string clip, PointD pin, int index = 0) =>
        CarrySurface.Create(Art, clip, index, Art.Frame(clip, index)!, pin)
        ?? throw new Xunit.Sdk.XunitException($"No carry surface for {clip} at {pin}");

    private static BellyDrag Hold(BellyDrag carry, int from, int through, bool mirrored, Func<int, PointD>? at = null)
    {
        for (var n = from; n <= through; n++) carry = carry.Step(at?.Invoke(n) ?? Still, n / 60.0, 1, mirrored);
        return carry;
    }

    /// <summary>tests/motion/main.swift:697-708 (carryPixels): renders the carry and checks there is skin under the pinch.</summary>
    private static byte[] CarryPixels(BellyDrag carry, bool mirrored)
    {
        const int side = 520;
        var rect = new RectD(116, 116, 288, 288);
        var pixels = CarryCanvas.Render(carry.Picture(rect, mirrored), side);
        var pin = carry.Surface.Grip(rect, mirrored);
        Assert.True(pixels[4 * ((int)pin.Y * side + (int)pin.X) + 3] > 70, $"no skin under the pinch at {pin}");
        return pixels;
    }

    // tests/motion/main.swift:735-746: held still, he settles to a rest angle that depends on where he's pinched.
    [Fact] public void HeldStillHeSettlesToAnAngleThatDependsOnThePinch()
    {
        var angles = new List<double>();
        foreach (var pin in new[] { new PointD(0.51, 0.57), new PointD(0.59, 0.40), new PointD(0.41, 0.80) })
        {
            var c = Hold(new BellyDrag(Surface("Desk_Idle", pin), Still, 0), 1, 240, false);
            var angle = c.Angle;
            c = c.Step(Still, 4.02, 1, false);
            Assert.True(Math.Abs(c.Angle - angle) < 0.001);
            angles.Add(angle);
        }
        Assert.True(angles.Max() - angles.Min() > 0.35 && Art.Clips["Desk_Idle"].Fps == 60);
    }

    public static TheoryData<string, double, double> Sites => new()
    {
        { "Desk_Idle", 0.41, 0.46 }, { "Desk_Idle", 0.52, 0.70 }, { "Desk_Idle", 0.745, 0.55 },
        { "Desk_Idle", 0.40, 0.625 }, { "Desk_Idle", 0.36, 0.86 }, { "Sleep_Back", 0.1354, 0.8021 },
    };

    // tests/motion/main.swift:747-768: visible skin under the pinch through startle, surrender and breathing
    // at six sites in both facings; a paw or the tail held takes its own supported pose.
    [Theory, MemberData(nameof(Sites))]
    public void SkinStaysUnderThePinchThroughStartleSurrenderAndBreathing(string clip, double x, double y)
    {
        var surface = Surface(clip, new PointD(x, y));
        foreach (var mirror in new[] { false, true })
        {
            var c = new BellyDrag(surface, Still, 0);
            for (var n = 1; n <= 94; n++)
            {
                c = c.Step(Still, n / 60.0, 1, mirror);
                if (n == 6) { Assert.True(c.Phase == LiftPhase.Startled && c.MaterialPin is not null); CarryPixels(c, mirror); }
                if (n == 32) { Assert.True(c.Phase == LiftPhase.Yielding && c.Load > 0.04); CarryPixels(c, mirror); }
            }
            Assert.True(c.Phase == LiftPhase.Cradled && c.Load > 0.085);
            if (clip == "Sleep_Back") Assert.Equal("Held_Tail", c.HeldClip);
            if (x == 0.745) Assert.Equal("Held_Paw_L", c.HeldClip);
            if (x == 0.40) Assert.Equal("Held_Paw_R", c.HeldClip);
            var blink = CarryPixels(c, mirror);
            c = Hold(c, 95, 141, mirror);
            Assert.NotEqual(blink, CarryPixels(c, mirror));
        }
    }

    // tests/motion/main.swift:769-786: the same belly and the same authored frames look and swing in opposite
    // directions; a drop starts where he's let go and ends on his perch, still arriving from up and right.
    [Fact] public void HeLooksAndSwingsWithTheDragAndDropsOntoHisPerch()
    {
        var belly = Surface("Desk_Idle", new PointD(0.52, 0.70));
        foreach (var mirror in new[] { false, true })
        {
            var moving = Hold(new BellyDrag(belly, Still, 0), 1, 100, mirror);
            var rest = moving.Angle;
            moving = Hold(moving, 101, 123, mirror, f => new PointD(7 * (f - 100), 5 * (f - 100)));
            Assert.True(moving.Look.X > 0.35 && moving.Look.Y > 0.25 && moving.Angle < rest - 0.15);
            CarryPixels(moving, mirror);
            moving = Hold(moving, 124, 147, mirror, f => new PointD(161 - 7 * (f - 123), 115 - 5 * (f - 123)));
            Assert.True(moving.Look.X < -0.35 && moving.Look.Y < -0.25 && moving.Angle > rest + 0.15);
            CarryPixels(moving, mirror);
            PointD start = new(120, 180), end = new(30, 20);
            var drop = new DeskDrop(moving, start, end, 1);
            Assert.True(drop.Position(0) == start && drop.Position(drop.Duration) == end);
            var near = drop.Position(drop.Duration - 1.0 / 60);
            Assert.True(near.Y > end.Y && near.X > end.X);
        }
    }

    // tests/motion/main.swift:305-310 (routineChecks): a mid-stride selection uses the same pixel and skin maps.
    [Fact] public void AMidStrideRoutineFrameCanBePickedUp()
    {
        var walker = Art.Clips["Life_Patrol"];
        var f = walker.Routine!.SampleAt(71);
        var image = Art.Frame("Life_Patrol", f)!;
        Assert.Equal(walker.Side * walker.Side * 4, image.Length);
        Assert.NotNull(CarrySurface.Create(Art, "Life_Patrol", f, image, new PointD(0.57, 0.60)));
    }

    [Fact] public void ASurfaceNeedsAPinOnTheFrameItsMapsAndSomeSkin()
    {
        var image = Art.Frame("Desk_Idle", 0)!;
        Assert.Null(CarrySurface.Create(Art, "Desk_Idle", 0, image, new PointD(1, 0.5)));
        Assert.Null(CarrySurface.Create(Art, "Desk_Idle", 0, image, new PointD(0.5, -0.01)));
        Assert.Null(CarrySurface.Create(Art, "No_Such_Clip", 0, image, new PointD(0.5, 0.5)));
        Assert.Null(CarrySurface.Create(Art, "Desk_Idle", 999, image, new PointD(0.5, 0.5)));      // no grip map for that frame
        Assert.Null(CarrySurface.Create(Art, "Desk_Idle", 0, image[..^4], new PointD(0.5, 0.5)));
        Assert.Null(CarrySurface.Create(Art, "Desk_Idle", 0, new byte[image.Length], new PointD(0.5, 0.5)));  // no skin
    }

    [Fact] public void TheSurfaceWeighsHimEveryFourthPixel()
    {
        // An opaque 40-pixel block at (100, 60): sampled every 4 pixels, its centre of mass is (118, 78).
        const int side = 288;
        var image = new byte[side * side * 4];
        for (var y = 60; y < 100; y++)
            for (var x = 100; x < 140; x++) image[4 * (y * side + x) + 3] = 255;
        var pin = new PointD(0.4, 0.3);
        var surface = CarrySurface.Create(Art, "Desk_Idle", 0, image, pin)!;
        Assert.Equal(118.0 / side, surface.Mass.X, 12);
        Assert.Equal(78.0 / side, surface.Mass.Y, 12);
        var far = Math.Sqrt((from x in Enumerable.Range(25, 10) from y in Enumerable.Range(15, 10)
                             select Math.Pow(4.0 * x / side - 0.4, 2) + Math.Pow(4.0 * y / side - 0.3, 2)).Max());
        Assert.True(surface.Radius >= far + 0.30 - 1e-12);
        Assert.Equal((side, pin), (surface.Side, surface.Pin));
    }

    [Fact] public void TheGripIsThePinInTheRectMeasuredFromItsTop()
    {
        var surface = Surface("Desk_Idle", new PointD(0.52, 0.70));
        var rect = new RectD(10, 20, 200, 100);
        Assert.Equal(new PointD(10 + 0.52 * 200, 120 - 0.70 * 100), surface.Grip(rect, false));
        Assert.Equal(new PointD(10 + (1 - 0.52) * 200, 120 - 0.70 * 100), surface.Grip(rect, true));
    }

    [Fact] public void HeIsStartledThenYieldsThenIsCradled()
    {
        var carry = new BellyDrag(Surface("Desk_Idle", new PointD(0.52, 0.70)), Still, 10);
        Assert.Equal((0.0, LiftPhase.Startled), (carry.Age, carry.Phase));
        Assert.Equal(LiftPhase.Startled, carry.Step(Still, 10.31, 1, false).Phase);
        Assert.Equal(LiftPhase.Yielding, carry.Step(Still, 10.33, 1, false).Phase);
        Assert.Equal(LiftPhase.Yielding, carry.Step(Still, 11.17, 1, false).Phase);
        Assert.Equal(LiftPhase.Cradled, carry.Step(Still, 11.19, 1, false).Phase);
    }

    [Fact] public void SteppingLeavesTheOldCarryAsItWasAndIgnoresStaleTime()
    {
        var carry = new BellyDrag(Surface("Desk_Idle", new PointD(0.52, 0.70)), Still, 0);
        var later = carry.Step(new PointD(30, 0), 0.05, 1, false);
        Assert.Equal((0.0, 0.0, 0.0), (carry.Age, carry.Velocity.X, carry.Load));
        Assert.True(later.Age > 0 && later.Velocity.X > 0);
        Assert.Same(later, later.Step(new PointD(99, 99), 0.05, 1, false));
        Assert.Same(later, later.Step(new PointD(99, 99), 0.01, 1, false));
    }

    [Fact] public void TheDragsVelocityAndLookFollowThePinchAtTheirRates()
    {
        // One step of 0.05 s from rest: velocity eases toward the pinch's speed at 1 − e^(−24 dt), clamped to
        // ±1800 pt/s; the cruise at 1 − e^(−4.6 dt); the look toward 0.57 tanh((v + 0.42 drive) / 300) at 1 − e^(−10 dt).
        const double dt = 0.05;
        double follow = 1 - Math.Exp(-24 * dt), slow = 1 - Math.Exp(-4.6 * dt), glance = 1 - Math.Exp(-10 * dt);
        var carry = new BellyDrag(Surface("Desk_Idle", new PointD(0.52, 0.70)), Still, 0);
        var moved = carry.Step(new PointD(30, -12), dt, 1, false);
        double vx = 30 / dt * follow, vy = -12 / dt * follow;
        Assert.Equal(vx, moved.Velocity.X, 9);
        Assert.Equal(vy, moved.Velocity.Y, 9);
        Assert.Equal(0.57 * Math.Tanh((vx + 0.42 * vx * (1 - slow)) / 300) * glance, moved.Look.X, 12);
        Assert.Equal(0.48 * Math.Tanh((vy + 0.42 * vy * (1 - slow)) / 265) * glance, moved.Look.Y, 12);
        Assert.Equal(vx / 2, carry.Step(new PointD(30, -12), dt, 2, false).Velocity.X, 9);         // scale: points per design point
        var flung = carry.Step(new PointD(300, -300), dt, 1, false).Velocity;
        Assert.Equal((1800 * follow, -1800 * follow), (flung.X, flung.Y));
    }

    [Fact] public void HeldStillHeHangsAtRestBelowThePinchAndSagsFully()
    {
        foreach (var pin in new[] { new PointD(0.51, 0.57), new PointD(0.41, 0.80), new PointD(0.745, 0.55) })
        {
            var surface = Surface("Desk_Idle", pin);
            foreach (var mirror in new[] { false, true })
            {
                var c = Hold(new BellyDrag(surface, Still, 0), 1, 240, mirror);
                double rx = (surface.Mass.X - surface.Pin.X) * (mirror ? -1 : 1), ry = surface.Pin.Y - surface.Mass.Y;
                var rest = Math.Clamp(Math.Atan2(-rx, -ry), -2.48, 2.48) * Easing.Smooth((Math.Sqrt(rx * rx + ry * ry) - 0.025) / 0.27);
                Assert.Equal(rest, c.Angle, 6);
                Assert.Equal(0.055 + 0.039, c.Load, 6);
                Assert.Equal(new PointD(0, 0), c.Look);
            }
        }
    }

    [Fact] public void ABellyPinchYieldsThenBreathesAndAPawHoldsItsOwnTake()
    {
        // Held_Yield plays from 0.13 s; after its 63 frames he breathes (Held_Breathe) from its first frame.
        var belly = new BellyDrag(Surface("Desk_Idle", new PointD(0.52, 0.70)), Still, 0);
        Assert.Equal("Held_Yield", Hold(belly, 1, 6, false).HeldClip);
        Assert.Equal("Held_Breathe", Hold(belly, 1, 8 + 63 + 6, false).HeldClip);
        // A paw's take replaces both and loops past the yield's length.
        var paw = new BellyDrag(Surface("Desk_Idle", new PointD(0.745, 0.55)), Still, 0);
        Assert.Equal("Held_Paw_L", Hold(paw, 1, 6, false).HeldClip);
        Assert.Equal("Held_Paw_L", Hold(paw, 1, 8 + 183 + 30, false).HeldClip);
    }

    /// <summary>
    /// The pinch on a held take's frame, read independently of the carry: the face under the pinch in the lifted
    /// frame's pick map, its barycentric weights, plus what is left over within the map's 48 × 48 cell.
    /// </summary>
    private PointD PinOn(string clip, int index, PointD pin, HeldTrack track, int frame)
    {
        var picks = GripAtlas.Open(Path.Combine(Art.GripFolder, clip + ".pick"), Art.Clips[clip].Frames)!.Frame(index)!;
        var triangles = File.ReadAllBytes(Path.Combine(Art.GripFolder, "triangles.bin"));
        int x = (int)(pin.X * 48), y = (int)(pin.Y * 48), at = 4 * (y * 48 + x), face = picks[at] + 256 * picks[at + 1];
        double u = picks[at + 2] / 255.0, v = picks[at + 3] / 255.0;
        double[] weights = [1 - u - v, u, v];
        var p = new PointD(pin.X - (x + 0.5) / 48, pin.Y - (y + 0.5) / 48);
        for (var i = 0; i < 3; i++)
            p += track.Vertex(frame, BinaryPrimitives.ReadUInt16LittleEndian(triangles.AsSpan(6 * face + 2 * i))) * weights[i];
        return p;
    }

    private static void AssertNear(PointD expected, PointD? actual)
    {
        Assert.NotNull(actual);
        Assert.Equal(expected.X, actual.Value.X, 12);
        Assert.Equal(expected.Y, actual.Value.Y, 12);
    }

    [Fact] public void TheHeldTakeStartsAfterAnEighthOfASecondAndItsBreathingLoops()
    {
        // Frame (age − 0.13) × 60: at n/60 s that is frame n − 8 (n − 7.8 rounded down), from Held_Yield's first.
        var pin = new PointD(0.52, 0.70);
        HeldTrack yield = HeldTrack.Load("Held_Yield", Art)!, breathe = HeldTrack.Load("Held_Breathe", Art)!;
        var expected = new Dictionary<int, (HeldTrack Track, int Frame)>
        {
            [1] = (yield, 0), [8] = (yield, 0), [9] = (yield, 1), [70] = (yield, 62),
            [71] = (breathe, 0), [247] = (breathe, 176), [248] = (breathe, 0),
        };
        var carry = new BellyDrag(Surface("Desk_Idle", pin), Still, 0);
        for (var n = 1; n <= 248; n++)
        {
            carry = carry.Step(Still, n / 60.0, 1, false);
            if (!expected.TryGetValue(n, out var held)) continue;
            Assert.Equal(held.Track.Name, carry.HeldClip);
            AssertNear(PinOn("Desk_Idle", 0, pin, held.Track, held.Frame), carry.MaterialPin);
        }
    }

    [Fact] public void APawsTakeLoopsFromTheEndOfTheYield()
    {
        // Held_Paw_L (183 frames) opens with its own 63-frame yield, then loops frames 63-182.
        var pin = new PointD(0.745, 0.55);
        var paw = HeldTrack.Load("Held_Paw_L", Art)!;
        var carry = Hold(new BellyDrag(Surface("Desk_Idle", pin), Still, 0), 1, 190, false);
        AssertNear(PinOn("Desk_Idle", 0, pin, paw, 182), carry.MaterialPin);
        carry = carry.Step(Still, 191 / 60.0, 1, false);
        AssertNear(PinOn("Desk_Idle", 0, pin, paw, 63), carry.MaterialPin);
        carry = Hold(carry, 192, 196, false);
        AssertNear(PinOn("Desk_Idle", 0, pin, paw, 68), carry.MaterialPin);
    }

    [Fact] public void EachLayerIsPosedInItsOwnTextureAndPlacedSoThePinchesMeet()
    {
        var rect = new RectD(25, -4, 194, 194);
        var pad = 48.0 / 288;
        foreach (var mirror in new[] { false, true })
        {
            var c = Hold(new BellyDrag(Surface("Desk_Idle", new PointD(0.52, 0.70)), Still, 0), 1, 6, mirror, f => new PointD(4 * f, -3 * f));
            var picture = c.Picture(rect, mirror);
            double side = mirror ? -1 : 1, r = picture.Rotation;
            Assert.Equal((c.Surface.Grip(rect, mirror), c.Angle, new PointD(0, 0), mirror), (picture.Pivot, r, picture.Shift, picture.Mirrored));
            // The world's sag and look, turned back by his rotation into the texture (y down, flipped when mirrored).
            CrocoOffset Texture(PointD w) => new((float)((Math.Cos(r) * w.X + Math.Sin(r) * w.Y) * side), (float)(Math.Sin(r) * w.X - Math.Cos(r) * w.Y));
            double pickup = Easing.Smooth(c.Age / 0.15), picked = Easing.Smooth((pickup - 0.35) / 0.65);
            var (lifted, held) = (picture.Layers[0], picture.Layers[1]);
            Assert.Equal(1 - picked, lifted.Opacity, 12);
            Assert.Equal(picked, held.Opacity, 12);
            foreach (var layer in picture.Layers)
            {
                Assert.Equal((Texture(new PointD(0, -c.Load)), Texture(c.Look)), (layer.Pose.Weight, layer.Pose.Look));
                Assert.Equal(((float)(0.016 * (1 - Math.Cos(c.Age * 2.1))), 1f), (layer.Pose.Breath, layer.Pose.Amount));
            }
            Assert.True(Math.Abs(c.Look.X) > 0.05 && c.Load > 0.001);
            // The lifted frame matches toward the held take as it fades in; the held take is drawn as authored.
            Assert.Equal((new CrocoOffset(0.52f, 0.70f), (float)pickup), (lifted.Pose.Pin, lifted.Pose.Match));
            Assert.Equal(0f, held.Pose.Match);
            Assert.Equal(rect.InsetBy(-pad * rect.Width, -pad * rect.Height), lifted.Rect);
            var m = c.MaterialPin!.Value;
            Assert.Equal(new CrocoOffset((float)m.X, (float)m.Y), held.Pose.Pin);
            Assert.Equal(rect.OffsetBy((0.52 - m.X) * rect.Width * side, (m.Y - 0.70) * rect.Height).InsetBy(-pad * rect.Width, -pad * rect.Height), held.Rect);
        }
    }

    [Fact] public void TheWindowReachesPastTheFarthestSkinOrSwungLimbFromThePinch()
    {
        // The body's takes, every 8th frame and every 12th vertex, measured from the pinch on each frame.
        var pin = new PointD(0.52, 0.70);
        double swing = 0;
        foreach (var track in new[] { HeldTrack.Load("Held_Yield", Art)!, HeldTrack.Load("Held_Breathe", Art)! })
            for (var f = 0; f < track.Count; f += 8)
            {
                var grip = PinOn("Desk_Idle", 0, pin, track, f);
                for (var v = 0; v < track.VertexCount; v += 12) swing = Math.Max(swing, (track.Vertex(f, v) - grip).Length);
            }
        var image = Art.Frame("Desk_Idle", 0)!;
        double skin = 0;
        for (var y = 0; y < 288; y += 4)
            for (var x = 0; x < 288; x += 4)
                if (image[4 * (y * 288 + x) + 3] > 0) skin = Math.Max(skin, new PointD(x / 288.0 - pin.X, y / 288.0 - pin.Y).Length);
        Assert.Equal(Math.Max(skin, swing) + 0.30, Surface("Desk_Idle", pin).Radius, 9);
        // A speck of skin in the far corner reaches farther than any limb.
        var corner = Math.Sqrt(0.52 * 0.52 + 0.70 * 0.70);
        Assert.True(corner > swing);
        var speck = new byte[288 * 288 * 4];
        speck[3] = 255;
        var surface = CarrySurface.Create(Art, "Desk_Idle", 0, speck, pin)!;
        Assert.Equal(corner + 0.30, surface.Radius, 9);
        Assert.Equal(new PointD(0, 0), surface.Mass);
    }

    [Theory]
    [InlineData("Desk_Idle", 0.52, 0.70, 20, "Release_Quick")] // let go within 0.58 s
    [InlineData("Desk_Idle", 0.52, 0.70, 60, "Release_Body")]
    [InlineData("Desk_Idle", 0.745, 0.55, 60, "Release_Left")] // the left paw's take
    [InlineData("Sleep_Back", 0.1354, 0.8021, 60, "Release_Tail")]
    public void TheDropReleasesThroughATakeForHowLongAndWhereHeWasHeld(string clip, double x, double y, int heldFor, string take)
    {
        var pin = new PointD(x, y);
        var rect = new RectD(25, -4, 194, 194);
        var carry = Hold(new BellyDrag(Surface(clip, pin), Still, 0), 1, heldFor, false);
        var drop = new DeskDrop(carry, new PointD(120, 180), new PointD(30, 20), 1);
        // 0.3 of the way down: frame 0.3 / 0.69 × 28 of the release; 0.814: Desk_Recover 10 + 0.4 × 6.
        foreach (var (p, track, frame) in new[] { (0.3, take, 12), (0.69 + 0.31 * 0.4, DeskDrop.Clip, 12) })
        {
            var layer = Assert.Single(drop.Picture(rect, false, p * drop.Duration).Layers);
            var expected = PinOn(clip, 0, pin, HeldTrack.Load(track, Art)!, frame);
            Assert.Equal(expected.X, layer.Pose.Pin.X, 1e-6);        // single precision
            Assert.Equal(expected.Y, layer.Pose.Pin.Y, 1e-6);
        }
    }

    [Fact] public void ThePickedUpFrameHandsOverToTheHeldTakeWithinAFifthOfASecond()
    {
        var rect = new RectD(0, 0, 194, 194);
        var start = Hold(new BellyDrag(Surface("Desk_Idle", new PointD(0.52, 0.70)), Still, 0), 1, 1, false);
        Assert.Single(start.Picture(rect, false).Layers);                     // pickup ≈ 0: the frame he was in
        var crossing = Hold(start, 2, 6, false).Picture(rect, false);
        Assert.Equal(2, crossing.Layers.Count);                               // both, blended additively
        Assert.True(crossing.Blending);
        Assert.Equal(1, crossing.Layers.Sum(layer => layer.Opacity), 9);
        var held = Hold(start, 2, 12, false).Picture(rect, false);
        Assert.False(held.Blending);
        Assert.Equal(1.0, Assert.Single(held.Layers).Opacity);
        Assert.Equal(DragWarp.PaddedSide(288), held.Layers[0].Width);
    }

    [Fact] public void TheDropTakesLongerForAHigherFallAndArcsBySpeedAndRise()
    {
        var still = Hold(new BellyDrag(Surface("Desk_Idle", new PointD(0.52, 0.70)), Still, 0), 1, 60, false);
        Assert.Equal(new PointD(0, 0), still.Velocity);
        Assert.Equal(0.34, new DeskDrop(still, new PointD(0, 0), new PointD(0, 0), 1).Duration);
        Assert.Equal(0.98, new DeskDrop(still, new PointD(0, 1000), new PointD(0, 0), 1).Duration);
        Assert.Equal(Math.Sqrt(135 / 900.0) + 300 / 1500.0, new DeskDrop(still, new PointD(0, 100), new PointD(300, 0), 1).Duration, 12);
        // Falling 100 pt and 300 pt across at 150 %: it accelerates into contact (u²) over a 7 + 0.04 × 300 pt rise.
        var drop = new DeskDrop(still, new PointD(0, 150), new PointD(450, 0), 1.5);
        var half = drop.Position(drop.Duration / 2);
        Assert.Equal(225, half.X, 9);
        Assert.Equal(150 - 150 * 0.25 + 1.5 * 19 * 4 * 0.25, half.Y, 9);
        // From below the perch he is lobbed up onto it (smooth), over a 12 + 0.16 × 100 pt rise.
        var lob = new DeskDrop(still, new PointD(0, 0), new PointD(0, 100), 1);
        Assert.Equal(50 + 28 * 4 * 0.25, lob.Position(lob.Duration / 2).Y, 9);
        Assert.Equal(new PointD(0, 100), lob.Position(5));
    }

    [Fact] public void AtTouchdownTheDropShowsTheLandingFrameWhereTheClipWillPlayIt()
    {
        var rect = new RectD(25, -4, 194, 194);
        var carried = Hold(new BellyDrag(Surface("Desk_Idle", new PointD(0.52, 0.70)), Still, 0), 1, 90, false,
                           f => new PointD(3 * f, 2 * f));
        foreach (var mirror in new[] { false, true })
        {
            var drop = new DeskDrop(carried, new PointD(120, 180), new PointD(30, 20), 1);
            Assert.Same(carried, drop.Carry);
            var picture = drop.Picture(rect, mirror, drop.Duration);
            var layer = Assert.Single(picture.Layers);
            Assert.Equal(0, picture.Rotation, 12);
            Assert.Equal(1.0, layer.Opacity);
            var pad = 48.0 / 288;
            var drawn = layer.Rect.OffsetBy(picture.Shift.X, picture.Shift.Y);
            var expected = rect.InsetBy(-pad * rect.Width, -pad * rect.Height);
            Assert.Equal(expected.X, drawn.X, 9);
            Assert.Equal(expected.Y, drawn.Y, 9);
            Assert.Equal(expected.Width, drawn.Width, 9);
            // No pose is left (amount and match are 0): the warp is Desk_Recover's contact frame, set in the pad.
            Assert.Equal(new CrocoDeform(layer.Pose.Pin, layer.Pose.Weight, layer.Pose.Lag, layer.Pose.TailLag, layer.Pose.Look, layer.Pose.Breath, 0, 0), layer.Pose);
            var warp = layer.Warp();
            var frame = Art.Frame(DeskDrop.Clip, DeskDrop.ContactFrame)!;
            var width = layer.Width;
            for (var y = 0; y < width; y++)
                for (var x = 0; x < width; x++)
                    for (var k = 0; k < 4; k++)
                    {
                        var inside = x >= 48 && x < 48 + 288 && y >= 48 && y < 48 + 288;
                        var source = inside ? frame[4 * ((y - 48) * 288 + x - 48) + k] : 0;
                        if (Math.Abs(warp[4 * (y * width + x) + k] - source) > 2) Assert.Fail($"({x}, {y})[{k}]");
                    }
        }
    }

    [Fact] public void TheDropStartsAsTheCarryAndReleasesThroughItsTake()
    {
        var rect = new RectD(25, -4, 194, 194);
        var carried = Hold(new BellyDrag(Surface("Desk_Idle", new PointD(0.52, 0.70)), Still, 0), 1, 90, false);
        var drop = new DeskDrop(carried, new PointD(120, 180), new PointD(30, 20), 1);
        var atRelease = drop.Picture(rect, false, 0);
        var carriedPicture = carried.Picture(rect, false);
        Assert.Equal((carriedPicture.Rotation, carriedPicture.Layers.Count), (atRelease.Rotation, atRelease.Layers.Count));
        // Mid-fall the release take is drawn; by touchdown he is upright.
        Assert.NotEmpty(drop.Picture(rect, false, drop.Duration * 0.5).Layers);
        Assert.Equal(0, drop.Picture(rect, false, drop.Duration).Rotation, 12);
    }
}

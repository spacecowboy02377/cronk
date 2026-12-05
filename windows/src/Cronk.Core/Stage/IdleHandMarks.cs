using Cronk.Core.Motion;

namespace Cronk.Core.Stage;

/// <summary>
/// The drawn accents that sit alongside his lit accessories (Sources/IdleHandProps.swift): punch trails, hiccup
/// puffs and scratch marks, in the unmirrored 194-point actor square.
/// </summary>
internal static class IdleHandMarks
{
    private static readonly int[] Hiccups = [19, 51, 144];                                       // Sources/IdleHandProps.swift:28
    private static readonly int[] Scratches = [15, 25, 36, 50, 65];                              // Sources/IdleHandProps.swift:38
    private static readonly double[] TrailOffsets = [-3, 2.4];                                   // Sources/IdleHandProps.swift:18

    /// <summary>
    /// Two short strokes streaking back along a jabbing paw's path (Sources/IdleHandProps.swift:12-25): the far paw's
    /// jab behind him, the near paw's two jabs over him. Only while the punch is on and the paw shot forward over
    /// three beats, more than 3 points to the right and 5 in all.
    /// </summary>
    public static IReadOnlyList<AccentMark> PunchTrails(IdleStage stage, bool far)
    {
        var alpha = stage.Hold(0, 8, 178, 193);                                                  // Sources/IdleHandProps.swift:13
        var grip = far ? 1 : 0;
        var pad = stage.Socket(grip);
        var punch = far ? stage.Hold(40, 44, 47, 49) : stage.Hold(22, 25, 27, 29) + stage.Hold(87, 91, 94, 96);   // Sources/IdleHandProps.swift:14
        var past = stage.Socket(grip, Math.Max(0, stage.Frame - 3));                             // Sources/IdleHandProps.swift:15
        double dx = past.X - pad.X, dy = past.Y - pad.Y, d = double.Hypot(dx, dy);
        if (!(punch > 0.15 && dx < -3 && d > 5)) return [];                                      // Sources/IdleHandProps.swift:16
        double ux = dx / d, uy = dy / d, length = Math.Min(10, d * 0.56);                        // Sources/IdleHandProps.swift:17
        var marks = new List<AccentMark>(TrailOffsets.Length);
        foreach (var offset in TrailOffsets)
        {
            PointD a = new(pad.X + ux * 7 - uy * offset, pad.Y + uy * 7 + ux * offset);          // Sources/IdleHandProps.swift:19
            marks.Add(new LineMark(a, new PointD(a.X + ux * length, a.Y + uy * length), 1.0,
                                   new Ink(0xa46e61, alpha * 0.77)));                            // Sources/IdleHandProps.swift:22
        }
        return marks;
    }

    /// <summary>A puff of breath rising from his lip with each hiccup, the last one fuller (Sources/IdleHandProps.swift:27-35).</summary>
    public static IReadOnlyList<AccentMark> Hiccup(IdleStage stage)
    {
        var frame = stage.Frame;
        var marks = new List<AccentMark>();
        foreach (var start in Hiccups)
        {
            if (frame < start || frame >= start + 15) continue;                                  // Sources/IdleHandProps.swift:28
            var u = stage.Time(start, start + 15);
            var lip = stage.Socket(2, start);
            double size = start == 144 ? 1 : 0.68;                                               // Sources/IdleHandProps.swift:29
            var puff = Bezier.Oval(new RectD(-4 * size, -2.8 * size, (8 + 7 * u) * size, (5 + 4 * u) * size));   // Sources/IdleHandProps.swift:31
            Place(marks, new PointD(lip.X + 8 + 13 * u, lip.Y + 5 + 14 * u), -0.3, Math.Sin(Math.PI * u),        // Sources/IdleHandProps.swift:30
                  [new PathMark(puff, 1.25 * (1 - u), new Ink(0xd1ae87))]);                      // Sources/IdleHandProps.swift:32
        }
        return marks;
    }

    /// <summary>Two little hooks flicking at the scratching paw on each stroke (Sources/IdleHandProps.swift:37-49).</summary>
    public static IReadOnlyList<AccentMark> ScratchMarks(IdleStage stage)
    {
        var frame = stage.Frame;
        var marks = new List<AccentMark>();
        foreach (var start in Scratches)
        {
            if (frame < start || frame >= start + 9) continue;                                   // Sources/IdleHandProps.swift:38
            var pad = stage.Socket(0);
            var u = stage.Time(start, start + 9);
            var hooks = new AccentMark[2];
            for (var j = 0; j < 2; j++)
            {
                double x = j * 3 - 5;                                                            // Sources/IdleHandProps.swift:42
                hooks[j] = new PathMark([Bezier.Quad(new PointD(x, 6 + u * 3), new PointD(x - 1.6, 1 + u * 2), via: new PointD(x - 2.5, 4))],
                                        1.15, new Ink(0xb17e4b));                                // Sources/IdleHandProps.swift:43-45
            }
            Place(marks, new PointD(pad.X - 3, pad.Y + 2), -0.4, Math.Sin(Math.PI * u), hooks);  // Sources/IdleHandProps.swift:40
        }
        return marks;
    }

    // `place`: the marks drawn at an origin, turned and faded, and nothing while fully faded (Sources/IdleHandProps.swift:5-10).
    private static void Place(List<AccentMark> marks, PointD origin, double angle, double opacity, IReadOnlyList<AccentMark> inner)
    {
        if (opacity > 0) marks.Add(new PlacedMark(origin, angle, opacity, inner));
    }
}

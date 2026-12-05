using Cronk.Core.Art;
using Cronk.Core.Motion;

namespace Cronk.Core.Stage;

/// <summary>
/// The stage's hand-drawn marks (Sources/IdleStage.swift and Sources/IdleHandProps.swift) as data, in the order
/// <c>drawIdleActor</c> (Sources/IdleStage.swift:123-144) draws them round his sprite: <see cref="Behind"/>, the
/// sprite, <see cref="OverSprite"/>, the prop plate, then <see cref="Front"/>. Every mark is in the canonical,
/// unmirrored 194-point actor square, y up; the caller maps the square onto his rect and mirrors it when he faces left.
/// </summary>
public static class IdleStageMarks
{
    private const int StageAccentLength = 6;                                                     // Sources/IdleStage.swift:126
    private static readonly (int Impact, int Paw)[] BellyPats = [(24, 0), (35, 1), (47, 0), (58, 1), (69, 0), (78, 1)];   // Sources/IdleStage.swift:70

    /// <summary>
    /// drawIdleActor's guard (Sources/IdleStage.swift:125-126): the stage draws a routine whose first accent row has
    /// six numbers or more, or a clip with a prop plate. Without a routine he is drawn plain.
    /// </summary>
    public static bool UsesStage(RoutineInfo? routine, bool hasProps) =>
        routine is not null && ((routine.Accent is { Count: > 0 } rows ? rows[0].Length : 0) >= StageAccentLength || hasProps);

    /// <summary>
    /// What goes on before his sprite (Sources/IdleStage.swift:19-49, <c>behind</c>): Life_ShadowBox's cast
    /// <see cref="SilhouetteMark"/> then its far paw's punch trails, or Life_SignMarch's stomp dust and slam burst.
    /// </summary>
    public static IReadOnlyList<AccentMark> Behind(string name, int sample, RoutineInfo routine)
    {
        var stage = Stage(name, sample, routine);
        return name switch
        {
            "Life_ShadowBox" => Shadow(stage),
            "Life_SignMarch" => MarchDust(stage),
            _ => [],
        };
    }

    /// <summary>What goes on over his sprite and under the prop plate: Life_ShadowBox's near paw's punch trails (Sources/IdleStage.swift:135).</summary>
    public static IReadOnlyList<AccentMark> OverSprite(string name, int sample, RoutineInfo routine) =>
        name == "Life_ShadowBox" ? IdleHandMarks.PunchTrails(Stage(name, sample, routine), far: false) : [];

    /// <summary>What goes on over the prop plate (Sources/IdleStage.swift:50-59, <c>front</c>).</summary>
    public static IReadOnlyList<AccentMark> Front(string name, int sample, RoutineInfo routine)
    {
        var stage = Stage(name, sample, routine);
        return name switch
        {
            "Life_PawWash" => PawDrops(stage),
            "Life_Backpedal" => BubblePop(stage),
            "Life_CheekScratch" => IdleHandMarks.ScratchMarks(stage),
            "Life_Hiccups" => IdleHandMarks.Hiccup(stage),
            "Life_BellyPat" => BellyAnswer(stage),
            _ => [],
        };
    }

    private static IdleStage Stage(string name, int sample, RoutineInfo routine)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(routine);
        return new IdleStage(name, sample, routine);
    }

    // His silhouette projected onto the floor; the feet anchor it, so a raised paw moves it on that same frame
    // (Sources/IdleStage.swift:21-33). Nothing at all, far punch trails included, while it is faded out.
    private static IReadOnlyList<AccentMark> Shadow(IdleStage stage)
    {
        var alpha = stage.Hold(1, 19, 172, 192);                                                 // Sources/IdleStage.swift:22
        if (!(alpha > 0)) return [];
        const double floor = 20, skew = 0.57;                                                    // Sources/IdleStage.swift:26-27
        var marks = new List<AccentMark>
        {
            new SilhouetteMark(0.91, 0.014, skew, 0.23, 7 - skew * floor, floor * (1 - 0.23) - 1,   // Sources/IdleStage.swift:28-29
                               new Ink(0x41394e, 0.42 * alpha)),                                     // Sources/IdleStage.swift:31
        };
        marks.AddRange(IdleHandMarks.PunchTrails(stage, far: true));                                // Sources/IdleStage.swift:33
        return marks;
    }

    // A stomp's dust round his feet and the burst from under the note he slams down, both on the desk behind him
    // (Sources/IdleStage.swift:34-46). The row is DeskMotion's MarchRow; Socket takes pairs, so an index halves.
    private static IReadOnlyList<AccentMark> MarchDust(IdleStage stage)
    {
        var rows = stage.Routine.Accent;
        if (rows is null || stage.Sample < 0 || stage.Sample >= rows.Count || rows[stage.Sample].Length != MarchRow.Count) return [];
        var row = rows[stage.Sample];
        var head = IdleStage.Side * double.Hypot(row[MarchRow.Crown] - row[MarchRow.Centre], row[MarchRow.Crown + 1] - row[MarchRow.Centre + 1]);
        var marks = new List<AccentMark>();
        if (row[MarchRow.StompAge] >= 0 && row[MarchRow.StompFoot] != 0)                          // Sources/IdleStage.swift:41-43
            marks.Add(DeskAccents.StompDust(stage.Socket((row[MarchRow.StompFoot] > 0 ? MarchRow.SoleR : MarchRow.SoleL) / 2),
                                            row[MarchRow.StompAge], head));
        if (row[MarchRow.SlamAge] >= 0)                                                          // Sources/IdleStage.swift:44-46
            marks.Add(DeskAccents.SlamBurst(stage.Socket(MarchRow.NoteLeft / 2), stage.Socket(MarchRow.NoteRight / 2), row[MarchRow.SlamAge], head));
        return marks;
    }

    // Each pat's sound spreading from the pad as an arc, then a single answering trill at the patch the near paw
    // last played (Sources/IdleStage.swift:69-86).
    private static IReadOnlyList<AccentMark> BellyAnswer(IdleStage stage)
    {
        var frame = stage.Frame;
        var marks = new List<AccentMark>();
        foreach (var (impact, paw) in BellyPats)
        {
            if (frame < impact || frame >= impact + 10) continue;                                // Sources/IdleStage.swift:70
            var u = stage.Time(impact, impact + 10);
            double angle = paw == 0 ? 216 : 252;                                                 // Sources/IdleStage.swift:72
            marks.Add(new PathMark(Bezier.Arc(stage.Socket(paw, impact), 4 + 7 * u, angle, angle + 84),   // Sources/IdleStage.swift:73
                                   1.35 * (1 - u), new Ink(0xb17a3e, 0.9 * (1 - u))));               // Sources/IdleStage.swift:74
        }
        if (frame < 125 || frame > 148) return marks;                                            // Sources/IdleStage.swift:76
        double v = stage.Time(125, 148), alpha = Math.Sin(Math.PI * v);
        var pad = stage.Socket(0, 69);                                                           // Sources/IdleStage.swift:79
        for (var i = 0; i < 2; i++)
        {
            var x = pad.X - 4 - i * 3 - 4 * v;                                                   // Sources/IdleStage.swift:81
            var line = Bezier.Quad(new PointD(x, pad.Y - 2), new PointD(x - 0.5, pad.Y + 5), via: new PointD(x - 2.6, pad.Y + 2));
            marks.Add(new PathMark([line], 1.15, new Ink(0x9a6b45, alpha * (i == 0 ? 1 : 0.65))));  // Sources/IdleStage.swift:84
        }
        return marks;
    }

    // Two drops flicked off the paw, arcing back and shrinking (Sources/IdleStage.swift:87-96).
    private static IReadOnlyList<AccentMark> PawDrops(IdleStage stage)
    {
        var frame = stage.Frame;
        if (frame < 191 || frame > 209) return [];                                               // Sources/IdleStage.swift:88
        var u = stage.Time(191, 209);
        var start = stage.Socket(0, 191);
        var marks = new List<AccentMark>(2);
        for (var i = 0; i < 2; i++)
        {
            double v = i, rx = (1.7 - v * 0.4) * (1 - u), ry = 2.2 * (1 - u);                    // Sources/IdleStage.swift:93
            double x = start.X - (13 + 9 * v) * u, y = start.Y + (14 + 8 * v) * u - 17 * u * u;  // Sources/IdleStage.swift:92
            marks.Add(new OvalMark(new RectD(x - rx, y - ry, 2 * rx, 2 * ry), new Ink(0x8dd3d1, 1 - u)));   // Sources/IdleStage.swift:64-67
        }
        return marks;
    }

    // The bubble at his lip popping into seven streaks that fly out and fall (Sources/IdleStage.swift:98-110).
    private static IReadOnlyList<AccentMark> BubblePop(IdleStage stage)
    {
        var frame = stage.Frame;
        if (frame < 92 || frame > 109) return [];                                                // Sources/IdleStage.swift:99
        var lip = stage.Socket(2, 91);
        double u = stage.Time(92, 109), r = 24;                                                  // Sources/IdleStage.swift:100
        PointD p = new(lip.X + r * 0.89, lip.Y + r * 0.17);                                      // Sources/IdleStage.swift:101
        var marks = new List<AccentMark>(7);
        for (var i = 0; i < 7; i++)
        {
            double a = i * 2 * Math.PI / 7 + 0.16, dx = Math.Cos(a), dy = Math.Sin(a);            // Sources/IdleStage.swift:103
            double d = r + 13 * u, reach = d + 5 * (1 - u), fall = 6 * u * u;                    // Sources/IdleStage.swift:104-106
            marks.Add(new LineMark(new PointD(p.X + dx * d, p.Y + dy * d - fall), new PointD(p.X + dx * reach, p.Y + dy * reach - fall),
                                   2 * (1 - u), new Ink(i % 2 == 0 ? 0xe9a4bb : 0xe98e88, 1 - u)));   // Sources/IdleStage.swift:107
        }
        return marks;
    }
}

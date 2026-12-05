using Cronk.Core.Art;
using static Cronk.Core.Easing;

namespace Cronk.Core.Motion;

/// <summary>
/// The geometry of the desk accents of Sources/DeskMotion.swift:102-382 (star, angerVein, puff, marchMarks,
/// stompDust, slamBurst, poofNote and drawAccents) without Core Graphics: each returns the marks to stroke and
/// fill, in the order the Mac draws them. Design points, y up.
/// </summary>
public static class DeskAccents
{
    private static readonly (double Dx, double Dy, double Size)[] SteamLobes = [(-0.6, 0, 0.8), (0, 0.35, 1), (0.6, 0, 0.8)];     // Sources/DeskMotion.swift:130
    private static readonly (double Dx, double Dy, double Size)[] DustLobes = [(-0.55, 0, 0.75), (0, 0.3, 1), (0.55, 0, 0.75)];   // Sources/DeskMotion.swift:131
    private static readonly string[] Nudges = ["Nudge_Tap", "Nudge_Wave", "Nudge_Fuss", "Berry_Tantrum"];

    /// <summary>The star's polygon: eight points round <paramref name="center"/>, the odd ones 0.26 as long (Sources/DeskMotion.swift:102-111).</summary>
    public static IReadOnlyList<PointD> Star(PointD center, double r) =>
        Enumerable.Range(0, 8).Select(i =>
        {
            double a = i * Math.PI / 4, length = i % 2 == 0 ? r : r * 0.26;
            return new PointD(center.X + Math.Cos(a) * length, center.Y + Math.Sin(a) * length);
        }).ToArray();

    /// <summary>The anger vein's four curved strokes round <paramref name="p"/>, <paramref name="r"/> across (Sources/DeskMotion.swift:114-125).</summary>
    public static IReadOnlyList<Cubic> AngerVein(PointD p, double r) =>
        Enumerable.Range(0, 4).Select(i =>
        {
            var a = i * Math.PI / 2;
            PointD Turn(double x, double y) => new(p.X + r * (x * Math.Cos(a) - y * Math.Sin(a)), p.Y + r * (x * Math.Sin(a) + y * Math.Cos(a)));
            return new Cubic(Turn(0.95, 0.22), Turn(0.50, 0.22), Turn(0.22, 0.46), Turn(0.22, 0.95));
        }).ToArray();

    /// <summary>A puff's three lobes round <paramref name="p"/>, in units of <paramref name="r"/> (Sources/DeskMotion.swift:132-140).</summary>
    public static IReadOnlyList<RectD> Puff(PointD p, double r, PuffKind kind) =>
        (kind == PuffKind.Steam ? SteamLobes : DustLobes).Select(lobe =>
        {
            double cx = p.X + lobe.Dx * r, cy = p.Y + lobe.Dy * r, rr = r * lobe.Size;
            return new RectD(cx - rr, cy - rr, 2 * rr, 2 * rr);
        }).ToArray();

    /// <summary>
    /// Life_SignMarch's anger on a frame (Sources/DeskMotion.swift:161-191): the vein throbbing behind his crown
    /// and, through a huff, two puffs of steam from his nostrils in a layer. <paramref name="row"/> is the
    /// frame's <see cref="MarchRow"/> accent row; <paramref name="at"/> maps its uv into the picture.
    /// </summary>
    public static IReadOnlyList<AccentMark> MarchMarks(IReadOnlyList<double> row, int frame, Func<double, double, PointD> at)
    {
        var marks = new List<AccentMark>();
        PointD nose = at(row[MarchRow.Nose], row[MarchRow.Nose + 1]), crown = at(row[MarchRow.Crown], row[MarchRow.Crown + 1]),
               centre = at(row[MarchRow.Centre], row[MarchRow.Centre + 1]);
        var head = Math.Max(double.Hypot(crown.X - centre.X, crown.Y - centre.Y), 0.0001);
        var length = Math.Max(double.Hypot(nose.X - centre.X, nose.Y - centre.Y), 0.0001);
        var snout = new PointD((nose.X - centre.X) / length, (nose.Y - centre.Y) / length);
        var strength = row[MarchRow.Vein];
        if (strength > 0)
        {
            // Below his crown, where the sign never is: back from his snout only sideways.
            var pulse = 1 + 0.13 * Math.Sin(frame * 0.27);                                                      // Sources/DeskMotion.swift:171
            AddVein(marks, new PointD(centre.X + 0.55 * (crown.X - centre.X) - 0.4 * head * snout.X, centre.Y + 0.55 * (crown.Y - centre.Y)),
                    0.32 * head * strength * pulse, strength);
        }
        var t = row[MarchRow.Huff];
        if (!(t >= 0)) return marks;
        var profile = Smooth((Math.Abs(snout.X) - 0.3) / 0.5);                                                    // Sources/DeskMotion.swift:181
        var puffs = new List<AccentMark>(2);
        foreach (var (side, size) in new[] { (-1.0, 0.85), (1.0, 1.0) })
        {
            double dx = profile * snout.X + (1 - profile) * side, dy = profile * (0.25 + 0.25 * side) - (1 - profile) * 0.15;
            var n = Math.Max(double.Hypot(dx, dy), 0.0001);
            var reach = (0.15 + 0.35 * (1 - profile) + 0.9 * Math.Sqrt(t)) * head;                                // Sources/DeskMotion.swift:185
            var p = new PointD(nose.X + dx / n * reach, nose.Y + dy / n * reach + (0.1 + 0.25 * profile) * t * head);
            puffs.Add(new PuffMark(p, (0.10 + 0.22 * t) * head * size, PuffKind.Steam));                           // Sources/DeskMotion.swift:187
        }
        marks.Add(new LayerMark(0.95 * (1 - t) * Smooth(t * 5), puffs));                                          // Sources/DeskMotion.swift:179
        return marks;
    }

    /// <summary>
    /// A stomp's kick of dust at <paramref name="foot"/>, <paramref name="age"/> 0...1 through it, drawn behind him:
    /// two clouds rolling out along the desk and, for its first half, three impact lines (Sources/DeskMotion.swift:195-214).
    /// </summary>
    public static LayerMark StompDust(PointD foot, double age, double head)
    {
        var t = age;
        var marks = new List<AccentMark>();
        foreach (var side in new[] { -1.0, 1.0 })
            marks.Add(new PuffMark(new PointD(foot.X + side * (0.45 + 0.7 * t) * head, foot.Y + (0.05 + 0.15 * t) * head),
                                   (0.11 + 0.15 * t) * head, PuffKind.Dust));                                    // Sources/DeskMotion.swift:200-201
        if (t < 0.5)
        {
            double reach = (0.5 + 0.8 * t) * head, length = 0.3 * head * (1 - 2 * t), y = foot.Y + 0.25 * head;   // Sources/DeskMotion.swift:205
            foreach (var angle in new[] { 0.35, Math.PI / 2, Math.PI - 0.35 })
            {
                double dx = Math.Cos(angle), dy = 0.6 * Math.Sin(angle);
                marks.Add(new LineMark(new PointD(foot.X + dx * reach, y + dy * reach), new PointD(foot.X + dx * (reach + length), y + dy * (reach + length)),
                                       Math.Max(1.2, 0.07 * head), new Ink(0x8f7653)));                         // Sources/DeskMotion.swift:212
            }
        }
        return new LayerMark((1 - t) * Smooth(t * 6), marks);                                                    // Sources/DeskMotion.swift:197
    }

    /// <summary>
    /// The note slammed down, <paramref name="age"/> 0...1 through it, drawn behind it: dust bursting from under both
    /// bottom corners <paramref name="a"/> and <paramref name="b"/>, and impact lines from each (Sources/DeskMotion.swift:218-241).
    /// </summary>
    public static LayerMark SlamBurst(PointD a, PointD b, double age, double head)
    {
        var t = age;
        var marks = new List<AccentMark>();
        foreach (var (corner, other) in new[] { (a, b), (b, a) })
        {
            double outward = corner.X < other.X ? -1 : 1;
            for (var k = 0; k < 3; k++)
            {
                var reach = (0.05 + 0.35 * k + (0.5 + 0.25 * k) * t) * head;                                        // Sources/DeskMotion.swift:225
                var p = new PointD(corner.X + outward * reach, corner.Y + (0.04 + 0.22 * t) * head * (1 - 0.25 * k));
                marks.Add(new PuffMark(p, (0.16 + 0.18 * t) * head * (1 - 0.22 * k), PuffKind.Dust));              // Sources/DeskMotion.swift:227
            }
            if (!(t < 0.5)) continue;
            var length = 0.45 * head * (1 - 2 * t);                                                                 // Sources/DeskMotion.swift:231
            foreach (var angle in new[] { 0.25, 0.75 })
            {
                double dx = outward * Math.Cos(angle), dy = Math.Sin(angle), start = (0.3 + 0.9 * t) * head;
                marks.Add(new LineMark(new PointD(corner.X + dx * start, corner.Y + 0.1 * head + dy * start),
                                       new PointD(corner.X + dx * (start + length), corner.Y + 0.1 * head + dy * (start + length)),
                                       Math.Max(1.4, 0.08 * head), new Ink(0x8f7653)));                         // Sources/DeskMotion.swift:238
            }
        }
        return new LayerMark((1 - t) * Smooth(t * 8), marks);                                                    // Sources/DeskMotion.swift:220
    }

    /// <summary>
    /// Where the note at his feet vanishes, <paramref name="age"/> 0...1 from his flick: the middle of its board
    /// row (corners, 0...1, y up) in <paramref name="rect"/>; null for a short row (Sources/DeskMotion.swift:247-260).
    /// </summary>
    public static NotePoof? PoofNote(IReadOnlyList<double> board, RectD rect, bool mirrored, double age)
    {
        if (board.Count < 8) return null;
        double[] xs = [board[0], board[2], board[4], board[6]], ys = [board[1], board[3], board[5], board[7]];
        double cx = (xs.Min() + xs.Max()) / 2, cy = (ys.Min() + ys.Max()) / 2;
        var centre = new PointD(rect.MinX + (mirrored ? 1 - cx : cx) * rect.Width, rect.MinY + cy * rect.Height);
        return new NotePoof(centre, 1 - Smooth(age / 0.1), rect.Width / 194);                                    // Sources/DeskMotion.swift:254, 259
    }

    /// <summary>
    /// The accents drawn over a clip's frame <paramref name="sample"/> in <paramref name="rect"/> (y up), mirrored when
    /// he faces left: Sources/DeskMotion.swift:283-382, <c>drawAccents</c>. All accents key on the same frame as the
    /// rig: a routine's source beat, rounded.
    /// </summary>
    public static IReadOnlyList<AccentMark> Accents(string clip, int sample, RectD rect, bool mirrored, ClipInfo info)
    {
        var frame = (int)Math.Round(info.Routine?.BeatAt(sample) ?? sample, MidpointRounding.AwayFromZero);
        var w = rect.Width;
        PointD At(double x, double y) => new(rect.MinX + (mirrored ? 1 - x : x) * w, rect.MinY + y * rect.Height);
        var marks = new List<AccentMark>();
        var accent = info.Routine?.Accent;
        if (accent is not null && sample >= 0 && sample < accent.Count &&
            (accent[sample].Length == 2 || ((clip == "Life_Squats" || clip == "Life_ToeCheck") && accent[sample].Length == 8)))
            AddAccentMark(marks, clip, frame, accent[sample], w, mirrored, At);
        if (info.Bite is { } bite && frame >= bite && frame < bite + 21) AddBite(marks, info, bite, frame, rect, mirrored);
        // Draw marks in character space, with their own anticipation, hold and fade.
        if (clip == "Sleep_Back") AddSleep(marks, frame, w, At);
        if (Nudges.Contains(clip)) AddNudge(marks, clip, frame, info.Frames, w, At);
        if (clip == "Life_SignMarch" && accent is not null && sample >= 0 && sample < accent.Count && accent[sample].Length == MarchRow.Count)
            marks.AddRange(MarchMarks(accent[sample], frame, At));
        if (clip == "Reply_Hop" || clip == "New_Chat") AddSparkles(marks, clip, frame, w, At);
        if (clip == "Alert_Dash" || clip == "Swipe_Away") AddDash(marks, clip, frame, w, At);
        if (clip == "Alert_Skid" && frame > 5 && frame < 31) AddSkid(marks, frame, w, mirrored, At);
        return marks;
    }

    private static void AddStar(List<AccentMark> marks, PointD center, double r, Ink ink)
    {
        if (r > 0) marks.Add(new StarMark(center, r, ink));                                                         // Sources/DeskMotion.swift:103
    }

    private static void AddVein(List<AccentMark> marks, PointD p, double r, double alpha)
    {
        if (r > 0) marks.Add(new VeinMark(p, r, alpha));                                                           // Sources/DeskMotion.swift:115
    }

    // A routine's own mark: the toe check's glint and the squats' bead of sweat (Sources/DeskMotion.swift:289-310).
    private static void AddAccentMark(List<AccentMark> marks, string clip, int frame, double[] uv, double w, bool mirrored, Func<double, double, PointD> at)
    {
        double side = mirrored ? 1 : -1;
        var p = at(uv[^2], uv[^1]);
        if (clip == "Life_ToeCheck" && frame >= 97 && frame <= 124)
        {
            double t = (frame - 97) / 27.0, shine = Math.Sin(Math.PI * t);                                        // Sources/DeskMotion.swift:292
            p = new PointD(p.X + side * 0.026 * w, p.Y + 0.018 * w);
            AddStar(marks, p, w * 0.032 * shine, new Ink(0xffdb70, shine));
            AddStar(marks, p, w * 0.019 * shine, new Ink(0xfff9d7, shine));
        }
        if (clip == "Life_Squats" && frame >= 112 && frame <= 152)
        {
            var t = (frame - 112) / 40.0;                                                                        // Sources/DeskMotion.swift:298
            p = new PointD(p.X + side * (0.033 + 0.022 * t) * w, p.Y + (0.036 - 0.094 * t * t) * w);
            var r = 0.017 * w * Smooth(t * 6) * (1 - Smooth((t - 0.72) / 0.28));                                   // Sources/DeskMotion.swift:300
            PointD P(double dx, double dy) => new(p.X + side * r * dx, p.Y + r * dy);
            marks.Add(new DropMark([new Cubic(P(-0.30, 1.9), P(0.35, 0.88), P(1.75, -0.86), P(0, -1)),
                                    new Cubic(P(0, -1), P(-1.3, -1), P(-0.93, 1), P(-0.30, 1.9))], new Ink(0x9cd6e0)));
        }
    }

    // Sparkles popping from his lip as he bites (Sources/DeskMotion.swift:311-318).
    private static void AddBite(List<AccentMark> marks, ClipInfo info, int bite, int frame, RectD rect, bool mirrored)
    {
        double t = (frame - bite) / 21.0, pop = Math.Sin(Math.PI * t), w = rect.Width;
        var mouth = DeskMotion.Lip(info, bite, rect, mirrored);
        double[] angles = [0.30, 1.03, 2.22];
        for (var i = 0; i < angles.Length; i++)
        {
            var d = (0.035 + t * 0.10) * w;
            AddStar(marks, new PointD(mouth.X + Math.Cos(angles[i]) * d * (mirrored ? -1 : 1), mouth.Y + Math.Sin(angles[i]) * d),
                    (i == 1 ? 0.037 : 0.021) * w * pop, new Ink(i == 1 ? 0xffcd50 : 0xfff0b9, 1 - t));
        }
    }

    // Two z's rising and fading out of step (Sources/DeskMotion.swift:320-326).
    private static void AddSleep(List<AccentMark> marks, int frame, double w, Func<double, double, PointD> at)
    {
        for (var i = 0; i < 2; i++)
        {
            var u = (frame / 180.0 + i * 0.5) % 1;
            marks.Add(new GlyphMark("z", at(0.82 + 0.065 * u, 0.48 + 0.14 * u), w * (0.045 + u * 0.034), GlyphWeight.Bold,
                                    new Ink(0x83a6a3, Math.Sin(Math.PI * u) * 0.90)));
        }
    }

    // A nudge's question, wave or vein, in once it starts and out by its end (Sources/DeskMotion.swift:327-344).
    private static void AddNudge(List<AccentMark> marks, string clip, int frame, int frames, double w, Func<double, double, PointD> at)
    {
        double f = frame, end = frames;
        var alpha = Smooth((f - 5) / 9) * (1 - Smooth((f - end + 17) / 14));                                     // Sources/DeskMotion.swift:329
        if (clip == "Nudge_Tap")
            marks.Add(new GlyphMark("?", at(0.70, 0.70 + alpha * 0.04), w * 0.115, GlyphWeight.Heavy, new Ink(0x976a3b, alpha)));
        else if (clip == "Nudge_Wave")
            for (var i = 0; i < 3; i++)
            {
                var t = i / 2.0;
                marks.Add(new LineMark(at(0.28 - 0.035 * t, 0.68 + 0.07 * t), at(0.27 - 0.035 * t - 0.04 * alpha, 0.68 + 0.12 * t),
                                       w * 0.016, new Ink(0xf6b957, alpha)));
            }
        else
        {
            var pulse = 1 + 0.13 * Math.Sin(f * 0.27);
            AddVein(marks, at(0.31, 0.72 + 0.014 * Math.Sin(f * 0.19)), w * 0.036 * alpha * pulse, alpha);
        }
    }

    // Three stars about the hop's peak, or a new chat's second peak at 44 (Sources/DeskMotion.swift:348-355).
    private static void AddSparkles(List<AccentMark> marks, string clip, int frame, double w, Func<double, double, PointD> at)
    {
        var peak = clip == "New_Chat" && frame >= 42 ? 44 : 15;
        double u = Unit((frame - peak) / 34.0), alpha = Math.Sin(Math.PI * u);
        for (var i = 0; i < 3 && alpha > 0; i++)
        {
            double k = i;
            AddStar(marks, at(0.22 + k * 0.27 + (k - 1) * 0.05 * u, 0.68 + 0.13 * Math.Sin(k * 2) + 0.18 * u),
                    w * (i == 1 ? 0.030 : 0.023) * alpha, new Ink(i == 1 ? 0xf2a2a4 : 0xf5bd51, alpha));
        }
    }

    // Dust kicked up behind him as he runs, and a dash's bead of sweat (Sources/DeskMotion.swift:356-372).
    private static void AddDash(List<AccentMark> marks, string clip, int frame, double w, Func<double, double, PointD> at)
    {
        var u = frame % 20 / 20.0;
        for (var i = 0; i < 3; i++)
        {
            var age = (u + i / 3.0) % 1;
            var p = at(0.22 - age * 0.15, 0.09 + 0.07 * age);
            var r = (0.012 + age * 0.025) * w;
            marks.Add(new OvalMark(new RectD(p.X - r, p.Y - r / 2, 2 * r, r), new Ink(0xe5d5a2, (1 - age) * 0.70)));
        }
        if (clip != "Alert_Dash") return;
        var c = at(0.30 - 0.05 * u, 0.72 + 0.08 * u);
        var s = w * 0.017 * (1 - 0.28 * u);
        PointD P(double dx, double dy) => new(c.X + s * dx, c.Y + s * dy);
        marks.Add(new DropMark([new Cubic(P(0, 2), P(1, 0.3), P(1.5, -1), P(0, -1)),
                                new Cubic(P(0, -1), P(-1.6, -1), P(-1, 0), P(0, 2))], new Ink(0x99def0, 1 - 0.5 * u)));
    }

    // Three streaks flicked forward through the skid (Sources/DeskMotion.swift:373-381).
    private static void AddSkid(List<AccentMark> marks, int frame, double w, bool mirrored, Func<double, double, PointD> at)
    {
        var t = (frame - 5) / 26.0;
        for (var i = 0; i < 3; i++)
        {
            var p = at(0.71 + 0.054 * i + t * 0.045, 0.76 + 0.054 * (2 - i) + 0.06 * t);
            marks.Add(new LineMark(p, new PointD(p.X + (mirrored ? -1 : 1) * w * 0.037, p.Y + w * 0.054), w * 0.016, new Ink(0xffb94d, Math.Sin(Math.PI * t))));
        }
    }
}

using Cronk.Core.Art;
using static Cronk.Core.Easing;

namespace Cronk.Core.Motion;

/// <summary>
/// The free functions of Sources/DeskMotion.swift that compute positions and sizes: the pat squish,
/// his lip in a picture rect, and the shadow under him. Design points, y up.
/// </summary>
public static class DeskMotion
{
    /// <summary>
    /// How a pat squishes him, <paramref name="age"/> seconds after it: (width, height) scale about his feet.
    /// Squashed at once (14 % shorter, a little wider) so the pat visibly lands, a small stretch back, still
    /// again by half a second. (1, 1) before the pat and after (Sources/DeskMotion.swift:12-16, <c>squish</c>).
    /// </summary>
    public static SizeD Squish(double age)
    {
        var t = age;
        if (!(t >= 0 && t < 0.5)) return new SizeD(1, 1);                                          // Sources/DeskMotion.swift:13
        var s = 0.14 * Math.Exp(-t / 0.13) * Math.Cos(2 * Math.PI * t / 0.32) * (1 - Smooth((t - 0.4) / 0.1)); // Sources/DeskMotion.swift:14
        return new SizeD(1 + 0.55 * s, 1 - s);                                                     // Sources/DeskMotion.swift:15
    }

    /// <summary>
    /// His lip in <paramref name="rect"/> at <paramref name="frame"/> (clamped to the clip's keys), mirrored
    /// about the rect when he faces left (Sources/DeskMotion.swift:17-21, <c>lip</c>). The Swift force-unwraps
    /// the clip's mouth; a clip without one throws here.
    /// </summary>
    public static PointD Lip(ClipInfo clip, int frame, RectD rect, bool mirrored)
    {
        var keys = clip.Mouth is { Count: > 0 } mouth ? mouth
            : throw new InvalidOperationException($"Clip {clip.Name} has no mouth keys");
        var p = keys[Math.Min(keys.Count - 1, Math.Max(frame, 0))];
        return new PointD(rect.MinX + (mirrored ? 1 - p[0] : p[0]) * rect.Width, rect.MinY + p[1] * rect.Height);
    }

    /// <summary>
    /// The shadow under him: <paramref name="standing"/> as is for most clips, spread flat and thin while he
    /// lies down, and shrunk while he hops (Sources/DeskMotion.swift:262-280, <c>groundShadow</c>).
    /// <paramref name="frame"/> is the rendered sample; a routine maps it to its source beat.
    /// </summary>
    public static RectD GroundShadow(RectD standing, RectD picture, string clip, int frame, RoutineInfo? routine = null)
    {
        var beat = routine?.BeatAt(frame) ?? frame;
        double weight;
        switch (clip)
        {
            case "Sleep_Down": weight = Smooth((beat - 24) / 48); break;                                           // Sources/DeskMotion.swift:266
            case "Sleep_Back": weight = 1; break;                                                                  // Sources/DeskMotion.swift:267
            case "Sleep_Up": weight = 1 - Smooth((beat - 10) / 36); break;                                         // Sources/DeskMotion.swift:268
            case "Life_Backpedal": weight = Smooth((beat - 94) / 27) * (1 - Smooth((beat - 178) / 24)); break;     // Sources/DeskMotion.swift:269
            case "Life_FloorDetective": weight = 0.76 * Smooth((beat - 88) / 13) * (1 - Smooth((beat - 145) / 25)); break; // Sources/DeskMotion.swift:270
            case "Life_Hiccups":
                var hop = Smooth((beat - 139) / 10) * (1 - Smooth((beat - 149) / 13));                              // Sources/DeskMotion.swift:272
                return standing.InsetBy(standing.Width * 0.12 * hop, standing.Height * 0.11 * hop);                // Sources/DeskMotion.swift:273
            default: return standing;
        }
        var restingWidth = picture.Width * 0.82;                                                                   // Sources/DeskMotion.swift:276
        var restingHeight = picture.Height * 0.035;                                                                // Sources/DeskMotion.swift:277
        return standing.InsetBy((standing.Width - restingWidth) * weight / 2,
                                (standing.Height - restingHeight) * weight / 2);
    }
}

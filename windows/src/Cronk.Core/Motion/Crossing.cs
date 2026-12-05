using static Cronk.Core.Easing;

namespace Cronk.Core.Motion;

/// <summary>
/// His trip off the screen and back (Sources/DeskMotion.swift:65-100): swiping away to <see cref="Edge"/>, or
/// dashing in from it to <see cref="Home"/> and skidding to a stop. Points are his window origin (y up);
/// <see cref="Sign"/> is the side he left by (−1 left, 1 right).
/// </summary>
public sealed record Crossing(PointD From, PointD Home, double Edge, double Scale, bool Entering, double Sign)
{
    public double RunTime
    {
        get
        {
            var distance = Math.Abs(Edge - Home.X);
            return Math.Min(1.65, Math.Max(0.60, distance / (920 * Scale)));          // Sources/DeskMotion.swift:73
        }
    }

    /// <summary>Seconds for the whole trip.</summary>
    public double Length => Entering ? RunTime + 74.0 / 60 : Math.Max(0.85, 0.24 + RunTime * 0.72); // Sources/DeskMotion.swift:75

    /// <summary>Where his window is, which clip plays and its frame, <paramref name="seconds"/> into the trip.</summary>
    public (PointD Point, string Clip, int Frame) Sample(double seconds)
    {
        double t = Math.Max(0, seconds), run = RunTime;
        if (!Entering)
        {
            var u = Unit((t - 0.17) / (Length - 0.17));                                // Sources/DeskMotion.swift:79
            var slide = u * u * (1.45 - 0.45 * u);                                    // Sources/DeskMotion.swift:80
            return (new PointD(From.X + (Edge - From.X) * slide, From.Y + Math.Sin(Math.PI * u) * 4 * Scale),
                    "Swipe_Away", Math.Min(50, (int)(t * 60)));                        // Sources/DeskMotion.swift:81-82
        }
        var overshoot = -Sign * Math.Min(57 * Scale, Math.Abs(Edge - Home.X) * 0.25);  // Sources/DeskMotion.swift:84
        if (t < run)
        {
            var u = t / run;
            // Constant stride through the home mark, then brake in the next take.
            return (new PointD(Edge + (Home.X - Edge) * u, Home.Y), "Alert_Dash", (int)(t * 60) % 40); // Sources/DeskMotion.swift:88-89
        }
        var brake = t - run;
        double shift;
        if (brake < 0.30)
        {
            var u = Unit(brake / 0.30); shift = overshoot * (1 - Math.Pow(1 - u, 2));   // Sources/DeskMotion.swift:94
        }
        else
        {
            var u = Unit((brake - 0.30) / 0.48); shift = overshoot * (1 - Smooth(u));   // Sources/DeskMotion.swift:96
        }
        return (new PointD(Home.X + shift, Home.Y), "Alert_Skid", Math.Min(73, (int)(brake * 60))); // Sources/DeskMotion.swift:98
    }
}

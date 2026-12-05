using System.Text.Json.Serialization;

namespace Cronk.Core;

public readonly record struct SizeD(double Width, double Height);

public readonly record struct PointD(double X, double Y)
{
    public static PointD operator +(PointD a, PointD b) => new(a.X + b.X, a.Y + b.Y);
    public static PointD operator -(PointD a, PointD b) => new(a.X - b.X, a.Y - b.Y);
    public static PointD operator *(PointD a, double s) => new(a.X * s, a.Y * s);
    [JsonIgnore] public double Length => Math.Sqrt(X * X + Y * Y);
}

/// <summary>
/// A rectangle with its origin at (X, Y). Core keeps the Mac's y-up design coordinates, where (X, Y) is the
/// bottom-left (CGRect's minX/minY); the App's y-down pixels use it with (X, Y) at the top-left.
/// </summary>
public readonly record struct RectD(double X, double Y, double Width, double Height)
{
    public double Left => X;
    public double Top => Y;
    public double Right => X + Width;
    public double Bottom => Y + Height;
    public double MinX => X;
    public double MinY => Y;
    public double MaxX => X + Width;
    public double MaxY => Y + Height;
    public double MidX => X + Width / 2;
    public double MidY => Y + Height / 2;
    public PointD Center => new(MidX, MidY);
    public PointD Origin => new(X, Y);
    public SizeD Size => new(Width, Height);

    /// <summary>Half-open like CGRect.contains: the max edges are outside.</summary>
    public bool Contains(PointD p) => p.X >= MinX && p.X < MaxX && p.Y >= MinY && p.Y < MaxY;

    public RectD OffsetBy(double dx, double dy) => this with { X = X + dx, Y = Y + dy };

    /// <summary>Like CGRect.insetBy: positive insets shrink, negative ones grow.</summary>
    public RectD InsetBy(double dx, double dy) => new(X + dx, Y + dy, Width - 2 * dx, Height - 2 * dy);

    public RectD Union(RectD other)
    {
        double minX = Math.Min(MinX, other.MinX), minY = Math.Min(MinY, other.MinY);
        return new RectD(minX, minY, Math.Max(MaxX, other.MaxX) - minX, Math.Max(MaxY, other.MaxY) - minY);
    }
}

/// <summary>The Mac's easing helpers (Sources/DeskMotion.swift:6-7).</summary>
public static class Easing
{
    /// <summary><c>unit</c>: clamps to 0...1.</summary>
    public static double Unit(double n) => Math.Min(1, Math.Max(0, n));

    /// <summary><c>smooth</c>: smoothstep over 0...1.</summary>
    public static double Smooth(double t)
    {
        var u = Unit(t);
        return u * u * (3 - 2 * u);
    }
}

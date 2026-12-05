using Cronk.Core.Art;
using Cronk.Core.Desk;
using Cronk.Core.Motion;
using Cronk.Core.Sign;

namespace Cronk.Core.Pet;

/// <summary>What the pet reads of his art (Sources/Art.swift, <c>Art</c>), backed by the App's frame cache.</summary>
public interface IPetArt
{
    IReadOnlyDictionary<string, ClipInfo> Clips { get; }

    /// <summary>Frames as premultiplied RGBA for picking him up, and the grip maps.</summary>
    CarryArt Carry { get; }

    /// <summary>His handwriting, or null when the font is missing (the board then stays blank).</summary>
    SignFont? SignFont { get; }

    /// <summary>Where frame <paramref name="index"/> of <paramref name="clip"/> is solid; null when it can't be read.</summary>
    HitMap? Hits(string clip, int index);

    /// <summary>Starts decoding a routine's sheet and props in the background, so it is ready when it plays.</summary>
    void PrepareRoutine(string name);
}

/// <summary>
/// His window, as PetView sees its <c>NSWindow</c>. Desk coordinates: physical pixels with y up, that is
/// (x, −y) of a y-down screen pixel, so the Mac's maths carries over unchanged.
/// </summary>
public interface IPetWindow
{
    /// <summary>The window's frame; its origin is the bottom-left corner.</summary>
    RectD Frame { get; }

    void SetOrigin(PointD origin);

    /// <summary>Moves and resizes the window (the carry pads it so his swing fits).</summary>
    void SetFrame(RectD frame);

    /// <summary>Physical pixels per point on the window's monitor (its DPI ÷ 96): the click slop is 6 points.</summary>
    double PixelsPerPoint { get; }

    /// <summary>The cursor, or null when it can't be read.</summary>
    PointD? Cursor { get; }

    /// <summary>
    /// <c>visibleDeskOrigin</c> (Sources/Desktop.swift:3-11): the origin that keeps <paramref name="frame"/> inside
    /// the work area of the screen holding <paramref name="release"/> (else its centre, else the main screen).
    /// </summary>
    PointD VisibleOrigin(RectD frame, PointD? release);

    /// <summary>The pinch cursor shows while he is carried (NSCursor push and pop).</summary>
    void ShowPinch(bool pinching);
}

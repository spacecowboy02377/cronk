namespace Cronk.Core.Pet;

/// <summary>
/// The flying berry's window (Sources/BerryDesk.swift): one small topmost window that clicks pass through and that
/// never takes focus. Positions are desk coordinates: physical screen pixels with y pointing up, that is (x, −y) of a
/// y-down screen pixel.
/// </summary>
public interface IBerryDesk
{
    /// <summary>Shows the berry centred at <paramref name="position"/>, <paramref name="radius"/> px, turned <paramref name="spin"/> radians.</summary>
    void Show(PointD position, double radius, double spin);

    void Hide();

    bool IsShowing { get; }

    /// <summary>Where the berry is drawn on the desk now, if it shows.</summary>
    PointD? Centre { get; }
}

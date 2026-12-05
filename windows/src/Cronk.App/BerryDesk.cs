using Cronk.Core;
using Cronk.Core.Pet;

namespace Cronk.App;

/// <summary>
/// The berry you give him, in flight (Sources/BerryDesk.swift): one small topmost window that clicks pass through.
/// Nothing covers the screen and focus never moves. Positions are desk coordinates: physical pixels with y up. UI
/// thread only.
/// </summary>
internal sealed class BerryDesk(PropArt props) : IBerryDesk, IDisposable
{
    private FruitWindow? _fruit;

    public bool IsShowing => _fruit?.Visible == true;

    public PointD? Centre => IsShowing ? _fruit!.Centre : null;

    /// <summary>Shows the berry centred at a desk point, <paramref name="radius"/> px, turned <paramref name="spin"/> radians.</summary>
    public void Show(PointD position, double radius, double spin)
    {
        _fruit ??= new FruitWindow(props);
        _fruit.ShowBerry(position, radius, spin);
    }

    public void Hide() => _fruit?.Conceal();

    public void Dispose()
    {
        _fruit?.Dispose();
        _fruit = null;
    }
}

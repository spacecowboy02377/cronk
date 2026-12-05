namespace Cronk.Core.Pet;

/// <summary>
/// A single visit can produce one curious look. A parked cursor lets him go back to sleep
/// (Sources/Companion.swift:22-44, <c>DeskAttention</c>).
/// </summary>
internal sealed class DeskAttention
{
    private const double LookAfter = 0.36;     // Sources/Companion.swift:39
    private const double ForgetAfter = 0.9;    // Sources/Companion.swift:34
    private const double RestingFor = 2;       // Sources/Companion.swift:30

    private double? _entered;
    private double? _left;
    private bool _noticed;
    private double _lastOnFur = double.NegativeInfinity;

    public bool WantsPat { get; set; }

    /// <summary>Your cursor is resting on him now (or was, in the last 2 s): calm life starts nothing.</summary>
    public bool Resting(double time) => time - _lastOnFur < RestingFor;

    /// <summary>True once per visit, when the cursor has rested on his fur long enough to be noticed.</summary>
    public bool Visit(bool onFur, bool nearby, double time)
    {
        if (!nearby)
        {
            _left ??= time;
            if (time - (_left ?? time) > ForgetAfter) _noticed = false;
        }
        else
        {
            _left = null;
        }
        if (!onFur)
        {
            _entered = null;
            return false;
        }
        _lastOnFur = time;
        _entered ??= time;
        if (_noticed || !(time - (_entered ?? time) >= LookAfter)) return false;
        _noticed = true;
        return true;
    }

    public void Touch()
    {
        _noticed = true;
        _entered = null;
        WantsPat = true;
    }
}

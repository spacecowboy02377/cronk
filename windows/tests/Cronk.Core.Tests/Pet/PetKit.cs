using Cronk.Core.Art;
using Cronk.Core.Desk;
using Cronk.Core.Motion;
using Cronk.Core.Pet;
using Cronk.Core.Sessions;
using Cronk.Core.Sign;
using Cronk.Core.Tests.Sign;

namespace Cronk.Core.Tests.Pet;

/// <summary>
/// The "real" clock of tests/motion/main.swift: it stands still unless a check moves it, as CACurrentMediaTime
/// barely moves during a check; <see cref="Companion.Advance"/> and <see cref="Companion.At"/> run simulated time.
/// </summary>
internal sealed class TestClock
{
    public double Now { get; set; } = 1000;
}

/// <summary>His art as the checks need it: the real manifest and handwriting; frames only when packed art is given.</summary>
internal sealed class TestArt : IPetArt
{
    private static readonly Lazy<IReadOnlyDictionary<string, ClipInfo>> Manifest = new(() => ClipManifest.Load(RepoArt.Folder));

    public TestArt(CarryArt? carry = null)
    {
        Carry = carry ?? new CarryArt(Manifest.Value, RepoArt.Folder, (_, _) => null);
    }

    public IReadOnlyDictionary<string, ClipInfo> Clips => Carry.Clips;
    public CarryArt Carry { get; }
    public SignFont? SignFont => SignFixture.Font;
    public List<string> Prepared { get; } = [];

    public HitMap? Hits(string clip, int index) =>
        Carry.Frame(clip, index) is { } rgba ? HitMap.FromFrame(rgba, Clips[clip].Side) : null;

    public void PrepareRoutine(string name) => Prepared.Add(name);

    public static IReadOnlyDictionary<string, ClipInfo> RepoClips => Manifest.Value;
}

/// <summary>A window on a 1920 × 1080 desk (desk coordinates: y up, so the screen spans y −1080…0).</summary>
internal sealed class TestWindow(RectD frame) : IPetWindow
{
    public static readonly RectD Screen = new(0, -1080, 1920, 1080);

    public RectD Frame { get; private set; } = frame;
    public double PixelsPerPoint { get; set; } = 1;
    public PointD? Cursor { get; set; }
    public bool Pinching { get; private set; }

    public void SetOrigin(PointD origin) => Frame = Frame with { X = origin.X, Y = origin.Y };
    public void SetFrame(RectD frame) => Frame = frame;
    public void ShowPinch(bool pinching) => Pinching = pinching;

    public PointD VisibleOrigin(RectD frame, PointD? release) =>
        new(Math.Max(Screen.MinX, Math.Min(frame.MinX, Screen.MaxX - frame.Width)),
            Math.Max(Screen.MinY, Math.Min(frame.MinY, Screen.MaxY - frame.Height)));
}

/// <summary>The flying berry's window, recorded: where it shows, how big, and whether it is up.</summary>
internal sealed class TestBerryDesk : IBerryDesk
{
    public bool IsShowing { get; private set; }
    public PointD? Centre { get; private set; }
    public double Radius { get; private set; }
    public int Shows { get; private set; }

    public void Show(PointD position, double radius, double spin)
    {
        IsShowing = true; Centre = position; Radius = radius; Shows++;
    }

    public void Hide()
    {
        IsShowing = false; Centre = null;
    }
}

internal static class PetKit
{
    public const double UnixNow = 1_800_000_000;

    public static (Companion Pet, TestClock Clock) Fresh(int seed = 7, TestArt? art = null, Func<double>? idle = null)
    {
        var clock = new TestClock();
        var pet = new Companion(art ?? new TestArt(), new CompanionSetup
        {
            Clock = () => clock.Now, UnixNow = () => UnixNow + (clock.Now - 1000), Random = new Random(seed),
        })
        { InputIdle = idle ?? (() => 0) };   // someone is at the PC unless a check says otherwise
        return (pet, clock);
    }

    public static Waiting Waiting(string name, double age = 0) =>
        new("Codex", "verify", "Desk test", "question", name, UnixNow - age);

    public static Update Status(IReadOnlyList<Waiting>? waits = null, string? kind = null, bool busy = false) =>
        new(0, waits ?? [], kind is null ? [] : [new Activity(kind, "Codex", "Desk test")], busy);

    public static Update Turn(string kind, string project, string source = "Claude") =>
        new(0, [], [new Activity(kind, source, project)], kind == "work");

    /// <summary>Steps a pet through time until <paramref name="done"/> holds; the time it did, or null.</summary>
    public static double? Walk(Companion pet, double from, double to, Func<Companion, bool> done, double step = 0.2)
    {
        for (var t = from; t <= to; t += step)
        {
            pet.Advance(t);
            if (done(pet)) return t;
        }
        return null;
    }
}

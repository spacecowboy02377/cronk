using Cronk.Core.Art;
using Cronk.Core.Life;
using Cronk.Core.Motion;
using Cronk.Core.Sign;

namespace Cronk.Core.Pet;

/// <summary>
/// The note lying at his feet: the last frame of <paramref name="Clip"/>'s prop plate at <paramref name="Rect"/>,
/// with its handwriting. While it vanishes, <paramref name="Poof"/> says how (draw the note scaled by its
/// shrink about its centre, then the poof flipbook at <paramref name="PoofAge"/>).
/// </summary>
public sealed record RestingNote(string Clip, RectD Rect, bool Mirrored, SignOverlay? Sign, NotePoof? Poof, double PoofAge);

/// <summary>
/// Everything one frame of him draws, in order, worked out from his state (Sources/Companion.swift:642-687, <c>draw</c>).
/// All in the window's logical design space, y up (<see cref="Bounds"/>).
/// </summary>
public sealed record PetScene
{
    public required RectD Bounds { get; init; }
    public required string Clip { get; init; }
    public required int Frame { get; init; }
    public required bool Mirrored { get; init; }
    public required RectD Picture { get; init; }

    /// <summary>The ground shadow, an oval in #1C2720 at <see cref="ShadowAlpha"/>; none when 0.</summary>
    public required RectD Shadow { get; init; }
    public required double ShadowAlpha { get; init; }

    /// <summary>Carried or falling: draw only the shadow and this.</summary>
    public CarryPicture? Carry { get; init; }

    /// <summary>The pat squish, scaled about <see cref="SquishPivot"/>; it applies to the sprite only.</summary>
    public SizeD Squish { get; init; } = new(1, 1);
    public PointD SquishPivot { get; init; }

    /// <summary>The handwriting on the board in his paws this frame.</summary>
    public SignOverlay? Sign { get; init; }

    public RestingNote? Note { get; init; }

    /// <summary>The berry an idle routine holds or throws.</summary>
    public IdleBerry? Berry { get; init; }

    /// <summary>How much of the frame he was cut away from still shows over everything.</summary>
    public double? CutAlpha { get; init; }
}

public sealed partial class Companion
{
    private (string Key, SignInkPlan Plan, double Reference)? _signCache;

    /// <summary>What to draw now.</summary>
    public PetScene Scene()
    {
        var picture = Picture;
        var info = Clips.GetValueOrDefault(Clip);
        var footprint = DeskMotion.GroundShadow(Standing, picture, Clip, FrameNumber, info?.Routine)
            .OffsetBy((picture.MinX - DesignSpace.PetPicture.MinX) / 0.64, 0);
        var scene = new PetScene
        {
            Bounds = Bounds, Clip = Clip, Frame = FrameNumber, Mirrored = Mirrored, Picture = picture,
            Shadow = footprint, ShadowAlpha = 0.16, CutAlpha = CutAlpha,
        };
        if (_hanging is { } carry) return scene with { ShadowAlpha = 0, Carry = carry.Picture(picture, Mirrored) };
        if (_dropping is { } drop)
        {
            var here = Global(new PointD(0, 0));
            return scene with
            {
                Shadow = footprint.OffsetBy((drop.Home.X - here.X) / Scale, (drop.Home.Y - here.Y) / Scale),
                ShadowAlpha = 0.16 * Easing.Smooth(_dropAge / drop.Duration),
                Carry = drop.Picture(picture, Mirrored, _dropAge),
            };
        }
        return scene with
        {
            Squish = SquishScale,
            SquishPivot = footprint.Center,
            Sign = info is null ? null : SignOverlayFor(info, Clip, FrameNumber),
            Note = Note(),
            Berry = info?.Routine?.Sockets is not null
                ? IdleBerry.Sample(Clip, info, FrameNumber, picture, new RectD(0, 0, DesignSpace.Design.Width, DesignSpace.Design.Height), Mirrored)
                : null,
        };
    }

    /// <summary>
    /// While a request waits, the board stays at his feet with its message: leaning where he set it down, or lying
    /// flat where the march threw it. Answered, it stays until he poofs it (PutAwayGround's row: gone, the puff's age).
    /// </summary>
    private RestingNote? Note()
    {
        var rest = _ladder.RestingBoard.Clip;
        double[]? poof = null;
        if (Clip == "Life_SignPutAwayGround" && Clips.GetValueOrDefault(Clip)?.Routine?.Accent is { } rows && FrameNumber < rows.Count)
            poof = rows[FrameNumber];
        var noteWaits = (_ladder.BoardAtFeet && !Clip.StartsWith("Life_Sign", StringComparison.Ordinal)) || poof is [< 0.5, _];
        if (_restPlacement is not { } place || !Clips.TryGetValue(rest, out var info) || info.Frames <= 0) return null;
        var sign = SignOverlayFor(info, rest, info.Frames - 1);
        if (poof is [_, >= 0 and var age] && info.Routine?.Board is { Count: > 0 } board)
            return new RestingNote(rest, place.Rect, place.Mirrored, sign, DeskAccents.PoofNote(board[^1], place.Rect, place.Mirrored, age), age);
        return noteWaits ? new RestingNote(rest, place.Rect, place.Mirrored, sign, null, 0) : null;
    }

    /// <summary>What the board in <paramref name="name"/> shows at <paramref name="frame"/> (Sources/Companion.swift:620-641).</summary>
    private SignOverlay? SignOverlayFor(ClipInfo info, string name, int frame)
    {
        if (info.Routine?.Board is not { } rows || _art.SignFont is not { } font) return null;
        var message = SignMessage;
        IEnumerable<int[]>? ink = info.Routine.Ink;
        // The protest sign swaps to HELLOOO at the clip's swap beat, while its back is to you.
        if (name == "Life_SignMarch" && ink?.FirstOrDefault(w => w.Length == 3 && w[2] == 0) is { } swap)
        {
            message = message with { Main = SignMessages.Marching(frame, (swap[0] + swap[1]) / 2, message.Main) };
            ink = ink.Where(w => w.Length == 3 && w[2] != 0).ToList();
        }
        if (Alert is { Count: > 1 } alert && SignMessages.Project(alert, Clock) is { } sub)
            message = message with { Sub = sub, SubFallback = SignMessages.Source(alert, Clock) };
        var key = $"{name}|{message.Main}|{message.Sub}|{message.SubFallback}|{message.Seed}";
        if (_signCache?.Key != key)
            _signCache = (key, SignLayout.Layout(message, font, SignLayout.BoardAspect), SignProjection.Reference(rows, SignOverlay.BoardSpace));
        var cache = _signCache!.Value;
        return new SignOverlay(cache.Plan, SignOverlay.RevealAt(ink, frame), cache.Reference);
    }
}

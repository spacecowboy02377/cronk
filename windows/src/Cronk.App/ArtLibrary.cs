using System.Diagnostics;
using Cronk.Core.Art;
using Cronk.Core.Desk;
using Cronk.Core.Motion;
using Cronk.Core.Pet;
using Cronk.Core.Sign;

namespace Cronk.App;

/// <summary>
/// All his art for one run (Sources/Art.swift, <c>Art</c>): frames, prop plates, the carry's grips, his handwriting
/// and the poof. Missing frames or props stop the app with a message; a missing font leaves the board blank and a
/// missing poof lets the note just shrink away, as on the Mac.
/// </summary>
internal sealed class ArtLibrary : IPetArt, IDisposable
{
    public ArtLibrary(string artFolder, IReadOnlyDictionary<string, ClipInfo> clips)
    {
        Clips = clips;
        Frames = new FrameSource(artFolder, clips);
        Frames.Frame("Desk_Idle", 0);   // fail now, with a message, if the art can't be read
        Props = new PropArt(Path.Combine(artFolder, "props"));
        Carry = new CarryArt(clips, artFolder, Frames.Rgba);
        SignFont = LoadFont(artFolder);
        Poof = LoadPoof(artFolder);
    }

    public IReadOnlyDictionary<string, ClipInfo> Clips { get; }
    public FrameSource Frames { get; }
    public PropArt Props { get; }
    public CarryArt Carry { get; }
    public SignFont? SignFont { get; }
    public Flipbook? Poof { get; }

    /// <summary>Where the frame is solid. UI thread: it decodes the frame the window is about to draw anyway.</summary>
    public HitMap? Hits(string clip, int index)
    {
        try
        {
            Frames.Frame(clip, index);
            return Frames.Hits;
        }
        catch (Exception e) when (e is IOException or InvalidDataException or ArtMissingException)
        {
            Trace.WriteLine($"Cronk: no hit map for {clip} frame {index}: {e.Message}");
            return null;
        }
    }

    public void PrepareRoutine(string name)
    {
        Frames.Prepare(name);
        Props.Prepare(name);
    }

    private static SignFont? LoadFont(string artFolder)
    {
        try { return new SignFont(ArtFolder.HandwritingFont(artFolder), Path.Combine(artFolder, "sign", "glyphs.svg")); }
        catch (SignFontError e)
        {
            Trace.WriteLine($"Cronk: the sign stays blank: {e.Message}");
            return null;
        }
    }

    private static Flipbook? LoadPoof(string artFolder)
    {
        try { return Flipbook.LoadPoof(artFolder); }
        catch (Exception e) when (e is FlipbookException or ArtMissingException or IOException)
        {
            Trace.WriteLine($"Cronk: the note will vanish without its poof: {e.Message}");
            return null;
        }
    }

    public void Dispose()
    {
        Poof?.Dispose();
        Props.Dispose();
        Frames.Dispose();
    }
}

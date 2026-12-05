using System.Buffers.Binary;

namespace Cronk.Core.Motion;

/// <summary>
/// The held takes a pinch drives (Sources/BellyDrag.swift:88-137): the pick map of the frame he was lifted in,
/// where the pinch lands on the shared mesh, and the take he plays: Held_Yield then Held_Breathe for the body,
/// or the paw's or tail's own supported take (which starts with its own yield and loops past it).
/// </summary>
internal sealed class CarryRig
{
    private static readonly Dictionary<byte, string> Variants = new()                    // Sources/BellyDrag.swift:127
    {
        [1] = "Held_Paw_L", [2] = "Held_Paw_R", [3] = "Held_Tail",
    };

    private CarryRig(CarryArt art, byte[] picks, byte[] triangles, GripContact contact, HeldTrack entry, HeldTrack loop, int loopFrom)
    {
        Art = art; Picks = picks; Triangles = triangles; Contact = contact; Entry = entry; Loop = loop; LoopFrom = loopFrom;
    }

    public CarryArt Art { get; }
    public byte[] Picks { get; }
    public byte[] Triangles { get; }
    public GripContact Contact { get; }
    public HeldTrack Entry { get; }
    public HeldTrack Loop { get; }
    public int LoopFrom { get; }

    public static CarryRig? Create(CarryArt art, string clip, int index, PointD pin)
    {
        if (!art.Clips.TryGetValue(clip, out var info)) return null;
        if (GripAtlas.Create(art.GripFile(clip + ".pick"), info.Frames)?.Frame(index) is not { } picks) return null;
        if (HeldTrack.Load("Held_Yield", art) is not { } entry) return null;
        if (art.GripFile("triangles.bin") is not { } triangles) return null;
        if (GripContact.Create(pin, picks, triangles, entry.VertexCount) is not { } contact) return null;
        var supports = art.GripFile("supports.bin");
        var part = supports is not null && contact.Face < supports.Length ? supports[contact.Face] : (byte)0;
        if (Variants.TryGetValue(part, out var name) && HeldTrack.Load(name, art) is { } supported &&
            supported.Count > entry.Count && supported.VertexCount == entry.VertexCount)
            return new CarryRig(art, picks, triangles, contact, supported, supported, entry.Count);
        if (HeldTrack.Load("Held_Breathe", art) is not { } breathing || breathing.VertexCount != entry.VertexCount) return null;
        return new CarryRig(art, picks, triangles, contact, entry, breathing, 0);
    }

    /// <summary>
    /// How far the mesh reaches from the pinch over the takes, in picture widths: bounds the rotating window
    /// around this particular grip, outstretched foot included (Sources/BellyDrag.swift:97-116).
    /// </summary>
    public double SwingRadius()
    {
        double far = 0;
        var tracks = Entry.Name == Loop.Name ? new[] { Entry } : [Entry, Loop];
        foreach (var track in tracks)
        {
            var bytes = track.Vertices.AsSpan();
            for (var frame = 0; frame < track.Count; frame += 8)                                 // Sources/BellyDrag.swift:103
            {
                var grip = Contact.Location(track, frame);
                var start = track.Offset(frame);
                for (var vertex = 0; vertex < track.VertexCount; vertex += 12)                   // Sources/BellyDrag.swift:106
                {
                    var k = start + vertex * 4;
                    var dx = BinaryPrimitives.ReadInt16LittleEndian(bytes[k..]) / 16384.0 - grip.X;
                    var dy = BinaryPrimitives.ReadInt16LittleEndian(bytes[(k + 2)..]) / 16384.0 - grip.Y;
                    far = Math.Max(far, dx * dx + dy * dy);
                }
            }
        }
        return Math.Sqrt(far);
    }
}

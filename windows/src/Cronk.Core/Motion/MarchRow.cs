namespace Cronk.Core.Motion;

/// <summary>
/// The indices of the Life_SignMarch accent row (19 values per frame), Sources/DeskMotion.swift:142-152.
/// tools/polish.py writes it in this order (MARCH_ROW there): keep the two in step. Pairs are (x, y) in the
/// plate's uv.
/// </summary>
public static class MarchRow
{
    public const int Nose = 0, Crown = 2, Centre = 4;   // pairs: his nose, the top of his head, its middle            Sources/DeskMotion.swift:145
    public const int Vein = 6, Huff = 7;                // how strong the vein is, how far through a huff (-1: none)    Sources/DeskMotion.swift:146
    public const int SoleR = 8, SoleL = 10;             // pairs: his soles                                             Sources/DeskMotion.swift:147
    public const int StompAge = 12, StompFoot = 13;     // how far through the stomp's dust (-1: none), which foot (1 R, -1 L)  Sources/DeskMotion.swift:148
    public const int NoteLeft = 14, NoteRight = 16;     // pairs: the note's bottom corners                             Sources/DeskMotion.swift:149
    public const int SlamAge = 18;                      // how far through the slam's dust (-1: none)                   Sources/DeskMotion.swift:150
    public const int Count = 19;                        //                                                              Sources/DeskMotion.swift:151
}

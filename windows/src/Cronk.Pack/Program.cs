using Cronk.Pack;

try
{
    var started = System.Diagnostics.Stopwatch.StartNew();
    switch (args)
    {
        case ["icon", var icns, var ico]:
            // Run again whenever art/Croco.icns changes: Cronk.App builds its icon from the .ico this writes.
            IconMaker.Make(icns, ico);
            Console.WriteLine($"Wrote {ico} from {icns}");
            return 0;
        case [var art, var output]:
            Packer.Pack(art, output);
            Console.WriteLine($"Packed {art} into {output} in {started.Elapsed.TotalSeconds:0.0} s");
            return 0;
        default:
            Console.Error.WriteLine("usage: cronk-pack <artFolder> <outFolder>\n       cronk-pack icon <Croco.icns> <Cronk.ico>");
            return 2;
    }
}
catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or Cronk.Core.Art.ArtMissingException)
{
    Console.Error.WriteLine($"cronk-pack: {e.Message}");
    return 1;
}

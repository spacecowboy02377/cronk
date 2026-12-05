using Cronk.Core.Sign;

namespace Cronk.Core.Tests.Sign;

/// <summary>
/// His handwriting wobbles from SplitMix64 (Sources/SignLayout.swift:149-161). The outputs are the reference
/// splitmix64.c vectors, so a seed writes the same letters on Windows as on the Mac.
/// </summary>
public class SplitMix64Tests
{
    [Fact] public void MatchesTheReferenceGenerator()
    {
        var zero = new SplitMix64(seed: 0);
        Assert.Equal([0xE220A8397B1DCDAFUL, 0x6E789E6AA1B965F4UL, 0x06C45D188009454FUL], new[] { zero.Next(), zero.Next(), zero.Next() });
        var random = new SplitMix64(seed: 1234567);
        Assert.Equal([6457827717110365317UL, 3203168211198807973UL, 9817491932198370423UL, 4593380528125082431UL, 16408922859458223821UL],
            Enumerable.Range(0, 5).Select(_ => random.Next()).ToArray());
    }

    [Fact] public void SignedIsTheTop53BitsSpreadOverMinusOneToOne()
    {
        var random = new SplitMix64(seed: 42);
        Assert.Equal([0.4831297575436466, -0.6801792142461598, -0.4427977394897227],
            new[] { random.Signed(), random.Signed(), random.Signed() });
    }

    [Fact] public void CopiesReplayTheSameSequence()
    {
        var a = new SplitMix64(seed: 7);
        a.Next();
        var b = a;
        Assert.Equal(a.Next(), b.Next());
    }
}

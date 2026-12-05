using Cronk.Core.Art;

namespace Cronk.Core.Tests;

public class ClipManifestTests
{
    [Fact] public void LoadsEveryClip() => Assert.Equal(79, ClipManifest.Load(RepoArt.Folder).Count);

    [Fact] public void DeskIdleIsAPlainLoop()
    {
        var idle = ClipManifest.Load(RepoArt.Folder)["Desk_Idle"];
        Assert.Equal((60, 288, 8), (idle.Fps, idle.Side, idle.Columns));
        Assert.Null(idle.Routine);
    }

    [Fact] public void ReadingIsASeatedActivity()
    {
        var routine = ClipManifest.Load(RepoArt.Folder)["Calm_Read_Start"].Routine!;
        Assert.Equal(("Open his book", "Activity", true), (routine.Title, routine.Family, routine.Seated));
    }

    [Fact] public void BerryClipsKnowWhereHisMouthIs()
    {
        var hop = ClipManifest.Load(RepoArt.Folder)["Berry_Hop"];
        Assert.Equal(47, hop.Bite);
        Assert.Equal(hop.Frames, hop.Mouth!.Count);
        Assert.Equal([0.71821, 0.52807], hop.Mouth[0]);
    }

    [Fact] public void SignClipsCarryTheirBoardAndInk()
    {
        var done = ClipManifest.Load(RepoArt.Folder)["Life_SignDone"].Routine!;
        Assert.Equal([56, 136, 0], done.Ink![0]);
        Assert.Equal(8, done.Board![0].Length);
    }

    [Fact] public void RoutinesKeepTheirTravelSocketsAccentsAndRims()
    {
        var clips = ClipManifest.Load(RepoArt.Folder);
        Assert.NotNull(clips["Life_FloorDetective"].Routine!.Travel);
        Assert.NotNull(clips["Life_Dribble"].Routine!.Sockets);
        Assert.NotNull(clips["Life_Dribble"].Routine!.BerryRim);
        Assert.NotNull(clips["Calm_Read_Chuckle"].Routine!.Accent);
    }

    [Fact] public void MissingArtSaysWhere()
    {
        var ex = Assert.Throws<ArtMissingException>(() => ClipManifest.Load(@"C:\nowhere"));
        Assert.Contains(@"C:\nowhere", ex.Message);
    }

    [Fact] public void ACorruptManifestSaysWhere()
    {
        var folder = TestTemp.Folder();
        File.WriteAllText(Path.Combine(folder, "clips.json"), "{ not json");
        var ex = Assert.Throws<InvalidDataException>(() => ClipManifest.Load(folder));
        Assert.Contains(folder, ex.Message);
    }
}

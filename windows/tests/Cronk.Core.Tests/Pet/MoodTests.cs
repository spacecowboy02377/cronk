using static Cronk.Core.Tests.Pet.PetKit;

namespace Cronk.Core.Tests.Pet;

/// <summary>tests/motion/main.swift, <c>moodChecks</c> and <c>squishChecks</c>.</summary>
public class MoodTests
{
    [Fact]
    public void ACursorRestingOnHimGetsOneLookAPatAndThenTheSign()
    {
        var (friend, clock) = Fresh();
        var start = clock.Now;
        friend.NoticePointer(true, true, start);
        friend.NoticePointer(true, true, start + 0.15); Assert.Equal("Desk_Idle", friend.Clip);
        friend.NoticePointer(true, true, start + 0.4); Assert.Equal("Desk_Peer", friend.Clip);
        friend.Advance(start + 1.9); Assert.Equal("Desk_Peer", friend.Clip);
        friend.Advance(start + 2.9); Assert.Equal("Desk_Idle", friend.Clip);
        friend.NoticePointer(true, true, start + 3); Assert.Equal("Desk_Idle", friend.Clip);
        friend.NoticePointer(false, false, start + 4);
        friend.NoticePointer(false, false, start + 5);
        friend.NoticePointer(true, true, start + 5.1);
        friend.NoticePointer(true, true, start + 5.6); Assert.Equal("Desk_Peer", friend.Clip);
        friend.Pat(); Assert.Equal("Pat_Lean", friend.Clip);
        friend.Update(Status([Waiting("interrupt-pat")])); Assert.Equal("Stand_Up", friend.Clip);
        friend.Advance(clock.Now + 2); Assert.Equal("Life_SignWrite", friend.Clip);
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(28.0)]
    [InlineData(80.0)]
    public void HoweverOldTheRequestHeWritesItDownThenPutsItAwayAndCelebrates(double age)
    {
        var (pet, clock) = Fresh();
        pet.Update(Status([Waiting("Q", age)]));
        var begin = clock.Now;
        Assert.Equal("Stand_Up", pet.Clip);
        pet.Advance(begin + 3); Assert.Equal("Life_SignWrite", pet.Clip);
        pet.Update(Status(null, "reply")); Assert.Equal("Life_SignWrite", pet.Clip);
        Assert.NotNull(Walk(pet, begin + 3, begin + 15, p => p.Clip == "Life_SignPutAway"));
        Assert.NotNull(Walk(pet, begin + 15, begin + 22, p => p.Clip == "Reply_Hop"));
    }

    [Fact]
    public void AwayFiveMinutesHeSleepsAndAReplyWakesHimToCelebrate()
    {
        var idle = 0.0;
        var (pet, clock) = Fresh(idle: () => idle);
        var quiet = clock.Now;
        pet.Advance(quiet + 300); idle = 305;
        var dozed = Walk(pet, quiet + 300, quiet + 310, p => p.Clip == "Sleep_Down");
        Assert.NotNull(dozed);
        Assert.NotNull(Walk(pet, dozed!.Value, dozed.Value + 4, p => p.Clip == "Sleep_Back"));
        pet.Update(Status(null, "reply")); Assert.Equal("Sleep_Up", pet.Clip);
        var wake = clock.Now;
        pet.Advance(wake + 2); Assert.Equal("Stand_Up", pet.Clip);
        pet.Advance(wake + 4); Assert.Equal("Reply_Hop", pet.Clip);
    }

    [Fact]
    public void ABusySessionKeepsHimAwakeAndANewProjectIsCelebrated()
    {
        var (work, clock) = Fresh();
        work.Update(Status(null, null, busy: true)); work.Advance(clock.Now + 310);
        Assert.DoesNotContain("Sleep", work.Clip);
        var (party, partyClock) = Fresh();
        party.Update(Status(null, "new_project")); party.Advance(partyClock.Now + 2);
        Assert.Equal("New_Chat", party.Clip);
    }

    [Fact]
    public void AWaitingRequestEscalatesToPointThenMarchAndPoofsAwayWhenAnswered()
    {
        var (hold, clock) = Fresh();
        hold.Update(Status([Waiting("A")]));
        var requested = clock.Now;
        Assert.Null(Walk(hold, requested, requested + 24, p => p.Clip is "Life_SignPoint" or "Life_SignMarch"));
        Walk(hold, requested + 24, requested + 28, _ => false); Assert.Equal("Life_SignPoint", hold.Clip);
        Walk(hold, requested + 28, requested + 78, _ => false); Assert.Equal("Life_SignMarch", hold.Clip);
        // Answering mid-march: he finishes the march, poofs away the note lying at his feet, then carries on.
        var flat = hold.SignMessage.Main;
        hold.Update(Status()); Assert.Equal("Life_SignMarch", hold.Clip);
        Assert.NotNull(Walk(hold, requested + 78, requested + 90, p => p.Clip == "Life_SignPutAwayGround"));
        Assert.Equal(flat, hold.SignMessage.Main);   // the note keeps its words as it poofs
        Assert.NotNull(Walk(hold, requested + 90, requested + 96, p => !p.Clip.StartsWith("Life_Sign", StringComparison.Ordinal)));
    }

    [Fact]
    public void APatSquishesHimAtOnceAndHeIsStillAgainWithinHalfASecond()
    {
        var (friend, clock) = Fresh();
        Assert.Equal(new SizeD(1, 1), friend.SquishScale);
        friend.Update(Status([Waiting("squish-check")]));   // during an alert a pat only calms him
        friend.Advance(clock.Now + 0.1);
        friend.Pat();
        Assert.True(friend.SquishScale.Height < 0.9);
        Assert.True(friend.Scene().Squish.Height < 0.9);     // the drawn pet is squished about his feet
        clock.Now += 0.6;                                   // the squish reads the real clock
        Assert.Equal(new SizeD(1, 1), friend.SquishScale);
    }
}

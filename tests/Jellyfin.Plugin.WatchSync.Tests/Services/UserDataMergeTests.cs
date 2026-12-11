using System;
using Jellyfin.Plugin.WatchSync.Services;

namespace Jellyfin.Plugin.WatchSync.Tests.Services;

public class UserDataMergeTests
{
    private static readonly DateTime March1 = new(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime March3 = new(2026, 3, 3, 0, 0, 0, DateTimeKind.Utc);

    public static TheoryData<SyncedFields, CopyState> OneDisabledField => new()
    {
        { new SyncedFields(Played: false), new CopyState(true, 0, 0, null, 100) },
        { new SyncedFields(Position: false), new CopyState(false, 0, 40, null, 100) },
        { new SyncedFields(PlayCount: false), new CopyState(false, 3, 0, null, 100) },
        { new SyncedFields(LastPlayedDate: false), new CopyState(false, 0, 0, March3, 100) },
    };

    // Each case: the disabled field differs between the copies, so a merge that ignored the
    // setting would copy the other copy's value into the second one.
    public static TheoryData<SyncedFields, CopyState, CopyState, CopyState> MergeWithOneDisabledField => new()
    {
        { new SyncedFields(Played: false), new CopyState(true, 0, 0, null, 100), new CopyState(false, 0, 0, null, 100), new CopyState(false, 0, 0, null, 100) },
        { new SyncedFields(Position: false), new CopyState(false, 0, 40, March3, 100), new CopyState(false, 0, 0, null, 100), new CopyState(false, 0, 0, March3, 100) },
        { new SyncedFields(PlayCount: false), new CopyState(false, 3, 0, null, 100), new CopyState(false, 1, 0, null, 100), new CopyState(false, 1, 0, null, 100) },
        { new SyncedFields(LastPlayedDate: false), new CopyState(false, 0, 0, March3, 100), new CopyState(false, 0, 0, null, 100), new CopyState(false, 0, 0, null, 100) },
    };

    [Fact]
    public void AfterMigration_HistoryIsCopiedToTheBlankCopy()
    {
        var watched = new CopyState(true, 2, 0, March3, 100);
        var blank = new CopyState(false, 0, 0, null, 100);

        var merged = UserDataMerge.Merge([watched, blank]);

        Assert.Equal(watched, merged[0]);
        Assert.Equal(watched, merged[1]);
    }

    [Fact]
    public void FinishedCopy_WinsOverUnplayed_AndClearsResumePoints()
    {
        var played = new CopyState(true, 1, 0, March3, 100);
        var inProgress = new CopyState(false, 0, 40, March1, 100);

        var merged = UserDataMerge.Merge([played, inProgress]);

        Assert.All(merged, m => Assert.True(m.Played));
        Assert.All(merged, m => Assert.Equal(0, m.PositionTicks));
        Assert.All(merged, m => Assert.Equal(March3, m.LastPlayedDate));
    }

    [Fact]
    public void Rewatch_OfAPlayedCopy_SyncsItsResumePoint()
    {
        var rewatched = new CopyState(true, 1, 40, March3, 100);
        var played = new CopyState(true, 1, 0, March1, 100);

        var merged = UserDataMerge.Merge([rewatched, played]);

        Assert.All(merged, m => Assert.Equal(new CopyState(true, 1, 40, March3, 100), m));
    }

    [Fact]
    public void MarkedPlayedWithoutANewDate_ChangedCopyClearsTheResumePoint()
    {
        // Marking a copy played keeps its last played date, here the same as the other copy's.
        var inProgress = new CopyState(true, 1, 40, March3, 100);
        var markedPlayed = new CopyState(true, 1, 0, March3, 100);

        var merged = UserDataMerge.Merge([inProgress, markedPlayed], changed: 1);

        Assert.All(merged, m => Assert.Equal(0, m.PositionTicks));
    }

    [Fact]
    public void ResumePoint_ComesFromMostRecentCopy_ScaledToEachRuntime()
    {
        var older = new CopyState(false, 0, 10, March1, 100);
        var newer = new CopyState(false, 0, 40, March3, 100);
        var longerCut = new CopyState(false, 0, 0, null, 200);

        var merged = UserDataMerge.Merge([older, newer, longerCut]);

        Assert.Equal(40, merged[0].PositionTicks);
        Assert.Equal(40, merged[1].PositionTicks);
        Assert.Equal(80, merged[2].PositionTicks);
    }

    [Fact]
    public void ResumePoint_OfTheSourceCopy_IsKeptToTheTick()
    {
        // Scaling the source copy to its own runtime goes through a double: 36_000_000_049 / 72_000_000_000
        // * 72_000_000_000 truncates to 36_000_000_048, so the source copy must not be scaled.
        var source = new CopyState(false, 0, 36_000_000_049, March3, 72_000_000_000);
        var other = new CopyState(false, 0, 0, null, 72_000_000_000);

        var merged = UserDataMerge.Merge([source, other]);

        Assert.Equal(36_000_000_049, merged[0].PositionTicks);
    }

    [Theory]
    [InlineData(null, 100L)]
    [InlineData(0L, 100L)]
    [InlineData(100L, null)]
    [InlineData(100L, 0L)]
    public void ResumePoint_WithAnUnknownRuntime_IsCopiedUnscaled(long? sourceRuntime, long? otherRuntime)
    {
        var inProgress = new CopyState(false, 0, 40, March3, sourceRuntime);
        var other = new CopyState(false, 0, 0, null, otherRuntime);

        var merged = UserDataMerge.Merge([inProgress, other]);

        Assert.Equal(40, merged[1].PositionTicks);
    }

    [Fact]
    public void ResumePoint_NewerCopyStoppedAtTheStart_ClearsTheOlderOne()
    {
        var older = new CopyState(false, 0, 40, March1, 100);
        var newerAtStart = new CopyState(false, 0, 0, March3, 100);

        var merged = UserDataMerge.Merge([older, newerAtStart]);

        Assert.All(merged, m => Assert.Equal(0, m.PositionTicks));
    }

    [Fact]
    public void ResumePoint_NeverPlayedCopy_DoesNotClearAnUndatedOne()
    {
        var neverPlayed = new CopyState(false, 0, 0, null, 100);
        var undatedInProgress = new CopyState(false, 0, 40, null, 100);

        var merged = UserDataMerge.Merge([neverPlayed, undatedInProgress]);

        Assert.All(merged, m => Assert.Equal(40, m.PositionTicks));
    }

    [Fact]
    public void PlayCount_TakesTheHighest()
    {
        var merged = UserDataMerge.Merge([new CopyState(true, 3, 0, March1, 100), new CopyState(true, 1, 0, March1, 100)]);

        Assert.All(merged, m => Assert.Equal(3, m.PlayCount));
    }

    [Fact]
    public void DisabledField_KeepsEachCopyValue()
    {
        var a = new CopyState(true, 3, 0, March1, 100);
        var b = new CopyState(false, 1, 0, null, 100);

        var merged = UserDataMerge.Merge([a, b], new SyncedFields(PlayCount: false));

        Assert.True(merged[1].Played);
        Assert.Equal(1, merged[1].PlayCount);
    }

    [Theory]
    [MemberData(nameof(MergeWithOneDisabledField))]
    public void Merge_LeavesADisabledFieldPerCopy(SyncedFields fields, CopyState first, CopyState second, CopyState expectedSecond)
    {
        var merged = UserDataMerge.Merge([first, second], fields);

        Assert.Equal(expectedSecond, merged[1]);
    }

    [Fact]
    public void PlayedNotSynced_ResumePointStillReachesThePlayedCopy()
    {
        var played = new CopyState(true, 1, 0, March1, 100);
        var inProgress = new CopyState(false, 0, 40, March3, 100);

        var merged = UserDataMerge.Merge([played, inProgress], new SyncedFields(Played: false));

        Assert.Equal(new CopyState(true, 1, 40, March3, 100), merged[0]);
        Assert.Equal(new CopyState(false, 1, 40, March3, 100), merged[1]);
    }

    [Fact]
    public void IdenticalCopies_AreUnchanged()
    {
        var a = new CopyState(false, 0, 0, null, 100);

        var merged = UserDataMerge.Merge([a, a with { RuntimeTicks = 200 }]);

        Assert.Equal(a, merged[0]);
        Assert.Equal(a with { RuntimeTicks = 200 }, merged[1]);
    }

    [Fact]
    public void Reset_WithEveryFieldEnabled_ClearsAllFour()
    {
        var watched = new CopyState(true, 3, 40, March3, 100);

        var reset = UserDataMerge.Reset([watched, watched with { RuntimeTicks = 200 }]);

        Assert.Equal(new CopyState(false, 0, 0, null, 100), reset[0]);
        Assert.Equal(new CopyState(false, 0, 0, null, 200), reset[1]);
    }

    [Theory]
    [MemberData(nameof(OneDisabledField))]
    public void Reset_LeavesADisabledFieldIntact(SyncedFields fields, CopyState expected)
    {
        var watched = new CopyState(true, 3, 40, March3, 100);

        var reset = UserDataMerge.Reset([watched], fields)[0];

        Assert.Equal(expected, reset);
    }
}

using System;
using Jellyfin.Plugin.WatchSync.Configuration;
using Jellyfin.Plugin.WatchSync.Services;
using MediaBrowser.Controller.Entities.Movies;

namespace Jellyfin.Plugin.WatchSync.Tests.Services;

public class SyncSettingsTests
{
    private const string ExcludedUser = "11111111-2222-3333-4444-555555555555";

    // Guards a change of the configuration defaults: new installs would start disabled or sync fewer fields.
    [Fact]
    public void From_DefaultConfiguration_EnabledSyncsEveryFieldExcludesNothing()
    {
        var settings = SyncSettings.From(new PluginConfiguration());

        Assert.True(settings.Enabled);
        Assert.Equal(new SyncedFields(true, true, true, true), settings.Fields);
        Assert.Empty(settings.ExcludedLibraryIds);
        Assert.Empty(settings.ExcludedUserIds);
    }

    // Guards the enable switch: both syncs would run with the plugin disabled.
    [Fact]
    public void From_PluginDisabled_NotEnabled()
    {
        var settings = SyncSettings.From(new PluginConfiguration { IsEnabled = false });

        Assert.False(settings.Enabled);
    }

    // Guards the mapping of each checkbox to its field: a swap would sync a field the administrator unchecked.
    [Theory]
    [InlineData(nameof(SyncedFields.Played))]
    [InlineData(nameof(SyncedFields.Position))]
    [InlineData(nameof(SyncedFields.PlayCount))]
    [InlineData(nameof(SyncedFields.LastPlayedDate))]
    public void From_OneFieldUnchecked_OnlyThatFieldNotSynced(string field)
    {
        var config = new PluginConfiguration
        {
            SyncWatchedStatus = field != nameof(SyncedFields.Played),
            SyncPlaybackPosition = field != nameof(SyncedFields.Position),
            SyncPlayCount = field != nameof(SyncedFields.PlayCount),
            SyncLastPlayedDate = field != nameof(SyncedFields.LastPlayedDate),
        };

        var fields = SyncSettings.From(config).Fields;

        Assert.Equal(field != nameof(SyncedFields.Played), fields.Played);
        Assert.Equal(field != nameof(SyncedFields.Position), fields.Position);
        Assert.Equal(field != nameof(SyncedFields.PlayCount), fields.PlayCount);
        Assert.Equal(field != nameof(SyncedFields.LastPlayedDate), fields.LastPlayedDate);
    }

    // Guards the identity settings handed to both syncs: an unchecked provider would still group copies.
    [Fact]
    public void From_TmdbUncheckedTitleFallbackChecked_IdentityFollowsConfiguration()
    {
        var settings = SyncSettings.From(new PluginConfiguration { UseTmdbId = false, UseTitleYearFallback = true });

        Assert.Equal(["Imdb"], settings.Identity.MovieProviders);
        Assert.True(settings.Identity.TitleFallback);
    }

    // Guards a configuration saved without the excluded libraries element: the syncs would throw instead of excluding nothing.
    [Fact]
    public void From_NullExcludedLibraries_ExcludesNoLibrary()
    {
        var settings = SyncSettings.From(new PluginConfiguration { ExcludedLibraryIds = null! });

        Assert.Empty(settings.ExcludedLibraryIds);
        Assert.NotNull(settings.Reader.Read(new Movie { Name = "Heat" }));
    }

    // Guards the excluded libraries handed to both syncs: items of an excluded library would be synced.
    [Fact]
    public void From_ExcludedLibraries_KeptAsConfigured()
    {
        var settings = SyncSettings.From(new PluginConfiguration { ExcludedLibraryIds = ["aaaaaaaa-0000-0000-0000-000000000001"] });

        Assert.Equal(["aaaaaaaa-0000-0000-0000-000000000001"], settings.ExcludedLibraryIds);
    }

    // Guards user exclusion in both syncs: an excluded user's watch state would be synced.
    [Fact]
    public void IsExcluded_UserInExcludedList_True()
    {
        var settings = SyncSettings.From(new PluginConfiguration { ExcludedUserIds = [ExcludedUser] });

        Assert.True(settings.IsExcluded(Guid.Parse(ExcludedUser)));
    }

    // Guards user exclusion against excluding everyone: other users would stop being synced.
    [Fact]
    public void IsExcluded_UserNotInExcludedList_False()
    {
        var settings = SyncSettings.From(new PluginConfiguration { ExcludedUserIds = [ExcludedUser] });

        Assert.False(settings.IsExcluded(Guid.Parse("99999999-2222-3333-4444-555555555555")));
    }
}

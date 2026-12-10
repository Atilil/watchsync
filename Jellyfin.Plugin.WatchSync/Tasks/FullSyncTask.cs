using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Data.Enums;
using Jellyfin.Plugin.WatchSync.Configuration;
using Jellyfin.Plugin.WatchSync.Services;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Tasks;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.WatchSync.Tasks;

/// <summary>
/// Scheduled task that realigns the watch state of every group of copies, for every user.
/// Needed after files move: Jellyfin then reattaches the history to one copy only.
/// </summary>
public class FullSyncTask : IScheduledTask
{
    private readonly ILibraryManager _libraryManager;
    private readonly IUserManager _userManager;
    private readonly IUserDataManager _userDataManager;
    private readonly ILogger<FullSyncTask> _logger;
    private readonly GroupSync _groupSync;

    /// <summary>
    /// Initializes the full synchronization task.
    /// </summary>
    public FullSyncTask(
        ILibraryManager libraryManager,
        IUserManager userManager,
        IUserDataManager userDataManager,
        ILogger<FullSyncTask> logger)
    {
        _libraryManager = libraryManager;
        _userManager = userManager;
        _userDataManager = userDataManager;
        _logger = logger;
        _groupSync = new GroupSync(libraryManager, userDataManager, logger);
    }

    /// <inheritdoc />
    public string Name => "WatchSync Full Synchronization";

    /// <inheritdoc />
    public string Description => "Realigns watch history between all copies of the same media, for all users.";

    /// <inheritdoc />
    public string Category => "WatchSync";

    /// <inheritdoc />
    public string Key => "WatchSyncFullSync";

    /// <inheritdoc />
    public IEnumerable<TaskTriggerInfo> GetDefaultTriggers()
    {
        return new[]
        {
            new TaskTriggerInfo
            {
                Type = TaskTriggerInfoType.WeeklyTrigger,
                DayOfWeek = DayOfWeek.Sunday,
                TimeOfDayTicks = TimeSpan.FromHours(3).Ticks
            }
        };
    }

    /// <inheritdoc />
    public Task ExecuteAsync(IProgress<double> progress, CancellationToken cancellationToken)
    {
        var config = Plugin.Instance?.Configuration;
        if (config is null || !config.IsEnabled)
        {
            _logger.LogInformation("Plugin disabled, full sync skipped");
            return Task.CompletedTask;
        }

        progress.Report(0);
        var groups = FindCopyGroups(config, cancellationToken);
        _logger.LogInformation("Full sync: {GroupCount} group(s) of copies found", groups.Count);

        var users = _userManager.GetUsers()
            .Where(u => !config.ExcludedUserIds.Contains(u.Id.ToString()))
            .ToList();

        var options = GroupSync.OptionsFrom(config);

        var updated = 0;
        for (var u = 0; u < users.Count; u++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            updated += SyncUser(users[u], groups, options);
            progress.Report(20 + (80.0 * (u + 1) / users.Count));
        }

        _logger.LogInformation(
            "Full sync completed: {GroupCount} group(s), {UserCount} user(s), {Updated} copy(ies) updated",
            groups.Count,
            users.Count,
            updated);
        progress.Report(100);
        return Task.CompletedTask;
    }

    /// <summary>
    /// Groups every movie and episode outside the excluded libraries, and warns about each
    /// ambiguous copy so the administrator can fix its metadata.
    /// </summary>
    private List<List<BaseItem>> FindCopyGroups(PluginConfiguration config, CancellationToken cancellationToken)
    {
        var excludedLibraries = config.ExcludedLibraryIds ?? new List<string>();

        var items = new List<BaseItem>();
        var facts = new List<MediaFacts>();
        foreach (var item in _libraryManager.GetItemList(new InternalItemsQuery
        {
            IncludeItemTypes = [BaseItemKind.Movie, BaseItemKind.Episode],
            IsVirtualItem = false,
            Recursive = true
        }))
        {
            var itemFacts = MediaMatcher.ToFacts(item);
            if (itemFacts is not null && !MediaMatcher.IsInExcludedLibrary(item, excludedLibraries))
            {
                items.Add(item);
                facts.Add(itemFacts);
            }
        }

        _logger.LogInformation("Full sync: {ItemCount} movie(s) and episode(s) loaded", items.Count);
        cancellationToken.ThrowIfCancellationRequested();

        var grouping = CopyGrouping.Build(
            facts,
            MediaMatcher.MovieProviders(config),
            MediaMatcher.SeriesProviders(config),
            config.UseTitleYearFallback);

        foreach (var ambiguous in grouping.Ambiguous)
        {
            var item = items[ambiguous.Index];
            _logger.LogWarning(
                "Ambiguous copy not synced: {ItemName} ({ItemId}) in library {Library}, ids {Ids}, conflicting copies: {Conflicts}. Fix the provider ids of these copies.",
                item.Name,
                item.Id,
                MediaMatcher.GetLibrary(item)?.Name ?? "unknown",
                Describe(facts[ambiguous.Index]),
                string.Join("; ", ambiguous.ConflictingWith.Select(i => $"{items[i].Name} ({items[i].Id}) {Describe(facts[i])}")));
        }

        return grouping.Groups
            .Select(group => group.Select(i => items[i]).ToList())
            .ToList();
    }

    /// <summary>The provider ids of a copy, plus its series ids for an episode, for the log.</summary>
    private static string Describe(MediaFacts facts)
    {
        static string Ids(IReadOnlyDictionary<string, string>? ids)
            => ids is null || ids.Count == 0 ? "none" : string.Join(", ", ids.Select(i => $"{i.Key}={i.Value}"));

        return facts.Kind == MediaKind.Episode
            ? $"[series {Ids(facts.SeriesProviderIds)}, S{facts.Season}E{facts.Episode}]"
            : $"[{Ids(facts.ProviderIds)}]";
    }

    private int SyncUser(Jellyfin.Database.Implementations.Entities.User user, List<List<BaseItem>> groups, MergeOptions options)
    {
        var allItems = groups.SelectMany(g => g).ToList();
        var batch = allItems.Count > 0
            ? _userDataManager.GetUserDataBatch(allItems, user)
            : new Dictionary<Guid, UserItemData>();

        return groups.Sum(group => _groupSync.Apply(user, group, options, batch));
    }
}

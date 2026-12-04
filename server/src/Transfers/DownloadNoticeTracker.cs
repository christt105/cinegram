namespace Cinegram.Transfers;

/// <summary>
/// Decides which notices a download produces. Movies and failures are announced on their own;
/// the episodes of a season are counted together and reported through one progress message that
/// is replaced by a final message once every task of the season is resolved. It only returns what
/// to send, edit or delete, so it never talks to Telegram.
/// </summary>
public sealed class DownloadNoticeTracker
{
    private readonly object _gate = new();
    private readonly Dictionary<SeasonGroupKey, SeasonGroup> _groups = new();

    /// <summary>
    /// Registers a claimed task, joining the active group of its season when there is one. A retried
    /// task that already failed in that group takes its own place back instead of adding one.
    /// </summary>
    public void Register(DownloadJob job)
    {
        if (!IsEpisode(job)) return;
        lock (_gate)
        {
            var group = GetOrAdd(KeyOf(job));
            if (!group.Pending.Add(job.TaskId)) return;
            if (group.FailedTasks.Remove(job.TaskId))
            {
                group.Failed--;
                return;
            }
            group.Total++;
            group.Registered++;
        }
    }

    public IReadOnlyList<DownloadNotice> Completed(DownloadJob job, int placedEpisodes)
    {
        var bytes = job.Files.Sum(f => f.Filesize);
        if (!IsEpisode(job))
            return [new DownloadNotice(DownloadNoticeKind.Send, DownloadNoticeText.MovieReady(job, bytes))];

        lock (_gate)
        {
            var key = KeyOf(job);
            var group = Resolve(key, job);
            group.Completed++;
            group.Bytes += bytes;
            group.Episodes += Math.Max(placedEpisodes, 1);

            var notices = new List<DownloadNotice>();
            if (!Finish(key, group, job, notices))
            {
                var text = DownloadNoticeText.Progress(job, group.Completed, group.Total);
                notices.Add(group.ProgressMessageId is { } id
                    ? new DownloadNotice(DownloadNoticeKind.EditProgress, text, key, id)
                    : new DownloadNotice(DownloadNoticeKind.SendProgress, text, key));
            }
            return notices;
        }
    }

    public IReadOnlyList<DownloadNotice> Failed(DownloadJob job, string error)
    {
        var notices = new List<DownloadNotice>
        {
            new(DownloadNoticeKind.Send, DownloadNoticeText.Failure(job, error)),
        };
        if (!IsEpisode(job)) return notices;

        lock (_gate)
        {
            var key = KeyOf(job);
            var group = Resolve(key, job);
            group.Failed++;
            group.FailedTasks.Add(job.TaskId);
            Finish(key, group, job, notices);
        }
        return notices;
    }

    public IReadOnlyList<DownloadNotice> Cancelled(DownloadJob job)
    {
        var notices = new List<DownloadNotice>();
        if (!IsEpisode(job)) return notices;

        lock (_gate)
        {
            var key = KeyOf(job);
            if (!_groups.TryGetValue(key, out var group) || !group.Pending.Remove(job.TaskId)) return notices;
            group.Total--;
            Finish(key, group, job, notices);
        }
        return notices;
    }

    /// <summary>Records the id of the progress message that was just sent for a group.</summary>
    public void ProgressSent(SeasonGroupKey key, int messageId)
    {
        lock (_gate)
        {
            if (_groups.TryGetValue(key, out var group)) group.ProgressMessageId = messageId;
        }
    }

    private SeasonGroup Resolve(SeasonGroupKey key, DownloadJob job)
    {
        var group = GetOrAdd(key);
        if (!group.Pending.Remove(job.TaskId))
        {
            group.Total++;
            group.Registered++;
        }
        return group;
    }

    private SeasonGroup GetOrAdd(SeasonGroupKey key)
    {
        if (!_groups.TryGetValue(key, out var group))
            _groups[key] = group = new SeasonGroup();
        return group;
    }

    private bool Finish(SeasonGroupKey key, SeasonGroup group, DownloadJob job, List<DownloadNotice> notices)
    {
        if (group.Completed + group.Failed < group.Total) return false;

        _groups.Remove(key);
        if (group.ProgressMessageId is { } id)
            notices.Add(new DownloadNotice(DownloadNoticeKind.DeleteProgress, "", key, id));

        if (group.Completed == 0) return true;

        var text = group switch
        {
            { Failed: > 0 } => DownloadNoticeText.SeasonPartial(job, group.Completed, group.Total, group.Failed),
            { Registered: 1 } => DownloadNoticeText.EpisodeReady(job, group.Episodes, group.Bytes),
            _ => DownloadNoticeText.SeasonComplete(job, group.Episodes, group.Bytes),
        };
        notices.Add(new DownloadNotice(DownloadNoticeKind.Send, text));
        return true;
    }

    private static bool IsEpisode(DownloadJob job) => job is { MediaType: "tv", SeasonNumber: not null };

    private static SeasonGroupKey KeyOf(DownloadJob job) =>
        new(job.SeriesId ?? -job.TaskId, job.SeasonNumber ?? 0);
}

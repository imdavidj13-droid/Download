namespace Download.Core;
public static class QueuePolicy
{
    public static DownloadItem? Next(IEnumerable<DownloadItem> items,IEnumerable<Guid> active,IEnumerable<Guid> available,DateTimeOffset now)
    {
        var running=active.ToHashSet();var known=available.ToHashSet();
        return items.Where(i=>i.State==TransferState.Queued&&i.StartRequested&&
            !running.Contains(i.Id)&&known.Contains(i.Id)&&(!i.NotBefore.HasValue||i.NotBefore.Value<=now))
            .OrderByDescending(i=>i.Priority).ThenBy(i=>i.AddedAt).ThenBy(i=>i.Id).FirstOrDefault();
    }
}

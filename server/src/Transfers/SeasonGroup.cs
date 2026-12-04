namespace Cinegram.Transfers;

internal sealed class SeasonGroup
{
    public int Total { get; set; }
    public int Registered { get; set; }
    public int Completed { get; set; }
    public int Failed { get; set; }
    public int Episodes { get; set; }
    public long Bytes { get; set; }
    public int? ProgressMessageId { get; set; }
    public HashSet<int> Pending { get; } = new();
    public HashSet<int> FailedTasks { get; } = new();
}

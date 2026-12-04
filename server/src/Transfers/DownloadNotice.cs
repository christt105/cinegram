namespace Cinegram.Transfers;

/// <summary>
/// One thing to do in the chat. <see cref="Group"/> is set for progress messages, and
/// <see cref="MessageId"/> for the ones that act on a progress message already sent.
/// </summary>
public sealed record DownloadNotice(DownloadNoticeKind Kind, string Text, SeasonGroupKey? Group = null, int? MessageId = null);

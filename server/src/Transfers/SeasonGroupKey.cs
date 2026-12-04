namespace Cinegram.Transfers;

/// <summary>Identifies the episodes of one season of one series that are downloaded together.</summary>
public readonly record struct SeasonGroupKey(int SeriesId, int SeasonNumber);

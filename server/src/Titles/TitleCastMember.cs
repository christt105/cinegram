namespace Cinegram.Titles;

/// <summary>One of the first billed actors of a title. <see cref="ImageUrl"/> is null without a photo.</summary>
public sealed record TitleCastMember(string Name, string? Character, string? ImageUrl);

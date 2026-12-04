namespace Cinegram.Titles;

/// <summary>What relinking a title changes and what it cannot resolve. <see cref="Applied"/> says
/// whether the changes were written.</summary>
public sealed record RelinkPlan(IReadOnlyList<RelinkChange> Changed, IReadOnlyList<RelinkUnresolved> Unresolved, bool Applied = false);

using CheeseCommander.Core.Files;

namespace CheeseCommander.Core.Places;

/// <summary>A disk or another place that is mounted, as a person sees it.</summary>
/// <param name="Name">Its label or letter; never empty.</param>
/// <param name="Space">Null when it does not answer in time.</param>
public sealed record Drive(string Name, EntryPath Root, DiskSpace? Space);

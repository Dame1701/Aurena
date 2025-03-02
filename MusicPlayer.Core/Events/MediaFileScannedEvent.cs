namespace MusicPlayer.Core.Events;

public sealed record MediaFileScannedEvent(string? FilePath) : AppEvent;
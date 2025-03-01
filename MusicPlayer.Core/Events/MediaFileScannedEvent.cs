namespace MusicPlayer.Core.Events;

public record MediaFileScannedEvent(string? FilePath) : AppEvent;
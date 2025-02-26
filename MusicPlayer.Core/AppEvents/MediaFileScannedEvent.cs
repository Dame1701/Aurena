namespace MusicPlayer.Core.AppEvents;

public record MediaFileScannedEvent(string? FilePath) : ApplicationEvent;
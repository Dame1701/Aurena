namespace MusicPlayer.Core.Events;

public record MediaPlayerStateChangedEvent(PlayerState State) : AppEvent;
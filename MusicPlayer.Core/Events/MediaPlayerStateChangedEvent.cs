namespace MusicPlayer.Core.Events;

public sealed record MediaPlayerStateChangedEvent(PlayerState State) : AppEvent;
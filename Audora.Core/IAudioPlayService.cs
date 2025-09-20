// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.Models;

namespace Audora.Core;

public interface IAudioPlayService
{
    public ITrackCollection? PlayingTrackCollection { get; }
    
    public int PlayingTrackIndex { get; }
    
    public TrackPlayMode TrackPlayMode { get; set; }

    public PlayerState State { get; }

    public float Position { get; set; }

    public Track? GetTrackFromIndex(int index);
    
    public void Play();

    public void Pause();

    public void SkipPreviousTrack();

    public void SkipNextTrack();
}
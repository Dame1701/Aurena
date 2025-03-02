// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using MusicPlayer.Core.Models;

namespace MusicPlayer.Core.Services;

public interface IMediaPlayerEngine
{
    PlayerState State { get; }
    float Position { get; set; }
    void Load(Track track);
    void Play();
    void Pause();
    void Stop();
}
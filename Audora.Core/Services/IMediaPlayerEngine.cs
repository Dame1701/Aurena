// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.Models;

namespace Audora.Core.Services;

public interface IMediaPlayerEngine
{
    PlayerState State { get; }
    float Position { get; set; }
    void Load(Track track);
    void Play();
    void Pause();
    void Stop();
}
using Audora.Core;
using Audora.Core.Models;
using Audora.Core.Services;

namespace Audora.Infrastructure.Services;

public class DummyMediaPlayerEngine : IMediaPlayerEngine
{
    public PlayerState State { get; } = PlayerState.Ejected;
    public float Position { get; set; }
    public void Load(Track track)
    {
    }

    public void Play()
    {
    }

    public void Pause()
    {
    }

    public void Stop()
    {
    }
}
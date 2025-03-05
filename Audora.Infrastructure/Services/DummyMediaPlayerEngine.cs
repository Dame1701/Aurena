using Audora.Core;
using Audora.Core.Events;
using Audora.Core.MessageBus;
using Audora.Core.Models;
using Audora.Core.Services;

namespace Audora.Infrastructure.Services;

public class DummyMediaPlayerEngine : IMediaPlayerEngine
{
    private readonly Timer? _timer;
    private Track? _currentTrack;
    private TimeSpan _currentPosition;

    private TimeSpan _timeLeft;
    private readonly IMemoryMessageBus _messageBus;
    
    public PlayerState State { get; private set; } = PlayerState.Ejected;
    
    public float Position
    {
        get
        {
            if (_currentTrack == null || _currentTrack.Duration == TimeSpan.Zero)
                return 0;
        
            return (float)(_currentPosition / _currentTrack.Duration * 100);
        } 
        set
        {
            if (_currentTrack != null)
            {
                _currentPosition = _currentTrack.Duration * (value / 100);
                _timeLeft = _currentTrack.Duration - _currentPosition;
            }
        }
    }

    public DummyMediaPlayerEngine(IMemoryMessageBus messageBus)
    {
        _messageBus = messageBus;
        _timer = new Timer(TimerTick, null, TimeSpan.Zero, TimeSpan.FromSeconds(1));
    }
    
    public void Load(Track track)
    {
        _currentTrack = track;
    }

    public void Play()
    {
        State = PlayerState.Playing;
    }

    public void Pause()
    {
        State = PlayerState.Paused;
    }

    public void Stop()
    {
        State = PlayerState.Stopped;
    }

    private void TimerTick(object? args)
    {
        if (_timer is null)
        {
            return;
        }
        
        if (_currentTrack is null)
        {
            return;
        }

        if (_currentPosition < _currentTrack.Duration)
        {
            _currentPosition += TimeSpan.FromSeconds(1);
            _timeLeft = _currentTrack.Duration - _currentPosition;
            
            _messageBus.Publish(new TrackPositionChangedEvent(
                _currentTrack.Id, 
                Position,
                _currentTrack.Duration));
        }
        else
        {
            _messageBus.Publish(new TrackPlaybackFinishedEvent(_currentTrack.Id));
        }
    }
}
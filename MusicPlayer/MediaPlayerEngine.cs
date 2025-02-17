using System;
using LibVLCSharp.Shared;

namespace MusicPlayer;

public interface IMediaPlayerEngine
{
    event EventHandler? PositionChanged;
    float CurrentPosition { get; set; }
    void Load(string filename);
    void Play();
    void Pause();
    void Stop();
}

public class MediaPlayerEngine : IDisposable, IMediaPlayerEngine
{
    private readonly LibVLC? _libVlc;
    private Media? _media;
    private MediaPlayer? _mediaPlayer;

    public MediaPlayerEngine(bool enableDebugLogs = false)
    {
        _libVlc = new LibVLC(enableDebugLogs: enableDebugLogs);
    }

    public event EventHandler? PositionChanged;

    public float CurrentPosition
    {
        get
        {
            if (_mediaPlayer is not null)
            {
                return _mediaPlayer.Position * 100;
            }

            return 0;
        }
        set
        {
            if (_mediaPlayer is not null)
            {
                _mediaPlayer.Position = value / 100;
            }
        }
    }

    public void Load(string filename)
    {
        _mediaPlayer?.Dispose();
        _media?.Dispose();

        if (_libVlc is null)
        {
            throw new Exception("[BUG] LibVLC is not initialized");
        }

        _media = new Media(_libVlc, new Uri(filename));
        _mediaPlayer = new MediaPlayer(_media);
        _mediaPlayer.PositionChanged += RaisePositionChanged;
    }

    private void RaisePositionChanged(object? sender, MediaPlayerPositionChangedEventArgs args)
    {
        PositionChanged?.Invoke(sender, EventArgs.Empty);
    }
    
    public void Play()
    {
        _mediaPlayer?.Play();
    }

    public void Pause()
    {
        _mediaPlayer?.Pause();
    }

    public void Stop()
    {
        _mediaPlayer?.Stop();
    }

    public void Dispose()
    {
        if (_mediaPlayer is not null)
        {
            _mediaPlayer.PositionChanged -= RaisePositionChanged;
            _mediaPlayer?.Dispose();
        }

        _media?.Dispose();
        _libVlc?.Dispose();
    }
}
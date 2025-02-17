using System;
using LibVLCSharp.Shared;
using MusicPlayer.Models;
using TagLib.Tiff.Rw2;

namespace MusicPlayer;

public interface IMediaPlayerEngine
{
    event EventHandler? PositionChanged;
    event EventHandler? StateChanged;
    
    string? MediaPath { get; }
    PlayerState State { get; }
    float Position { get; set; }
    void Load(string filename);
    void Play();
    void Pause();
    void Stop();
}

internal class MediaPlayerEngine(bool enableDebugLogs = false) : IDisposable, IMediaPlayerEngine
{
    private readonly LibVLC? _libVlc = new(enableDebugLogs: enableDebugLogs);
    private Media? _media;
    private MediaPlayer? _mediaPlayer;

    public event EventHandler? PositionChanged;

    public event EventHandler? StateChanged;

    public string? MediaPath { get; private set; }
    
    public PlayerState State
    {
        get
        {
            if (_mediaPlayer is not null)
            {
                return _mediaPlayer.State switch
                {
                    VLCState.Playing => PlayerState.Playing,
                    VLCState.Paused => PlayerState.Paused,
                    VLCState.Stopped => PlayerState.Stopped,
                    _ => PlayerState.Idle
                };
            }

            return PlayerState.Ejected;
        }
    }
    
    public float Position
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
        if (!System.IO.File.Exists(filename))
        {
            return;
        }
        
        _mediaPlayer?.Dispose();
        _media?.Dispose();

        if (_libVlc is null)
        {
            throw new Exception("[BUG] LibVLC is not initialized");
        }

        _media = new Media(_libVlc, new Uri(filename));
        _mediaPlayer = new MediaPlayer(_media);
        _mediaPlayer.PositionChanged += RaisePositionChanged;
        _mediaPlayer.Playing += RaiseStateChanged;
        _mediaPlayer.Stopped += RaiseStateChanged;
        _mediaPlayer.Paused += RaiseStateChanged;

        MediaPath = filename;
    }

    private void RaisePositionChanged(object? sender, MediaPlayerPositionChangedEventArgs args)
    {
        PositionChanged?.Invoke(sender, EventArgs.Empty);
    }
    
    private void RaiseStateChanged(object? sender, EventArgs value)
    {
        StateChanged?.Invoke(sender, EventArgs.Empty);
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
            _mediaPlayer.Playing -= RaiseStateChanged;
            _mediaPlayer.Stopped -= RaiseStateChanged;
            _mediaPlayer.Paused -= RaiseStateChanged;
            _mediaPlayer?.Dispose();
        }

        _media?.Dispose();
        _libVlc?.Dispose();
    }
}
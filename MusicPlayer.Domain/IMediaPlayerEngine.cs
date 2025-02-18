namespace MusicPlayer.Domain;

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
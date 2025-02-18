using MusicPlayer.Core.Models;

namespace MusicPlayer.Core.EventArgs;

public class ScannerCompletedEventArgs(List<Album> albums, List<string> errors) : System.EventArgs
{
    public List<Album> Albums { get; } = albums;
    
    public List<string> Errors { get; } = errors;
}
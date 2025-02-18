namespace MusicPlayer.Core.Models;

public class Track(string filePath)
{
    public Guid Id { get; init; } = Guid.NewGuid();

    public string Name { get; set; } = "Unknown";
    
    public int Index { get; set; }
    
    public string FilePath { get; } = filePath;
}
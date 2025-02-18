namespace MusicPlayer.Core.Models;

public class Album
{
    public Guid Id { get; init; }
    public required string Name { get; set; }
    public required string Artist { get; set; }
    
    public int Year { get; set; }
    
    public byte[]? Artwork { get; set; }
    public List<Track> Tracks { get; } = [];
    public required string DirectoryPath { get; set; }
}
namespace MusicPlayer.Core.Models;

public class Album
{
    public Album(string name, string artist, uint year, string directoryPath)
    {
        Id = Guid.NewGuid();
        Name = name;
        Artist = artist;
        Year = year;
        DirectoryPath = directoryPath;
    }

    // Required for EF core
    private Album()
    {
    }
    
    public Guid Id { get; init; }
    public string Name { get; set; }
    public string Artist { get; set; }
    
    public uint Year { get; set; }
    
    public string? ArtworkPath { get; set; }
    public List<Track> Tracks { get; } = [];
    public string DirectoryPath { get; set; }
}
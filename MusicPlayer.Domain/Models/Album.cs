using Microsoft.VisualBasic;

namespace MusicPlayer.Domain.Models;

public record Album(
    Guid Id, 
    string Name, 
    string Artist,
    int Year, 
    byte[] Artwork, 
    List<Track> Tracks, 
    string DirectoryPath);
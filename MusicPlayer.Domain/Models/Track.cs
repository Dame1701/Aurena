namespace MusicPlayer.Domain.Models;

public record Track(Guid Id, string Name, int Index, string FilePath);
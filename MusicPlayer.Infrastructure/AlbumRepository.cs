using Microsoft.EntityFrameworkCore;
using MusicPlayer.Core.Models;

namespace MusicPlayer.Infrastructure;

public class AlbumRepository : IAlbumRepository
{
    private readonly MusicCollectionDbContext _context;

    public AlbumRepository()
    {
        _context = new MusicCollectionDbContext();
        _context.Database.EnsureCreated();
    }

    public void AddAlbum(Album album)
    {
        _context.Albums.Add(album);
        _context.SaveChanges();
    }

    public Album? GetAlbumById(Guid id)
    {
        return _context.Albums.Include(a => a.Tracks).FirstOrDefault(a => a.Id == id);
    }

    public List<Album> GetAllAlbums()
    {
        return _context.Albums.Include(a => a.Tracks).ToList();
    }

    public void UpdateAlbum(Album album)
    {
        _context.Albums.Update(album);
        _context.SaveChanges();
    }

    public void DeleteAlbum(Guid id)
    {
        var album = _context.Albums.Find(id);
        if (album != null)
        {
            _context.Albums.Remove(album);
            _context.SaveChanges();
        }
    }
}

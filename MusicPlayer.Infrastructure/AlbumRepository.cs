using Microsoft.EntityFrameworkCore;
using MusicPlayer.Core.Models;
using MusicPlayer.Core.Repositories;

namespace MusicPlayer.Infrastructure;

public class AlbumRepository : IAlbumRepository
{
    private readonly DbContext _context;
    private readonly DbSet<Album> _dbSet;
    
    public AlbumRepository(DbContext context)
    {
        _context = context;
        _context.Database.EnsureCreated();
        _dbSet = context.Set<Album>();
    }

    public void AddOrUpdateAlbum(Album album)
    {
        var entry = _dbSet.Entry(album);
        if (entry.State == EntityState.Detached)
        {
            _dbSet.Add(album);
        }
        _context.SaveChanges();
    }

    public Album? GetAlbumById(Guid id)
    {
        return _dbSet.Include(a => a.Tracks).FirstOrDefault(a => a.Id == id);
    }

    public List<Album> GetAllAlbums()
    {
        return _dbSet.Include(a => a.Tracks).ToList();
    }

    public Album? FindAlbumByName(string name)
    {
        return _dbSet.Include(a => a.Tracks).SingleOrDefault(a => a.Name == name);
    }
    
    public void DeleteAlbum(Guid id)
    {
        var album = _dbSet.Find(id);
        if (album == null)
        {
            return;
        }
        _dbSet.Remove(album);
        _context.SaveChanges();
    }
}

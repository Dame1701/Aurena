using Album.Plugin.Tracks;
using Aurena.Core;
using Aurena.Core.Abstractions;
using Aurena.Infrastructure.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using AlbumContext = Album.Plugin.Data.Repository.AlbumContext;
using AlbumRepository = Album.Plugin.Data.Repository.AlbumRepository;
using IAlbumRepository = Album.Plugin.Data.Repository.IAlbumRepository;
using AlbumEntity = Album.Plugin.Data.Models.Album;
using TrackEntity = Album.Plugin.Data.Models.AlbumTrack;

namespace Album.Plugin.Tests;

public sealed class AlbumTrackSourceTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly IMediaPoolService _mediaPool = Substitute.For<IMediaPoolService>();
    private readonly ServiceProvider _provider;

    public AlbumTrackSourceTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:;Foreign Keys=False");
        _connection.Open();

        var services = new ServiceCollection();
        services.AddDbContext<AlbumContext>(o => o.UseSqlite(_connection));
        services.AddScoped<IAlbumRepository, AlbumRepository>();
        services.AddUnitOfWork<AlbumContext>();
        _provider = services.BuildServiceProvider();

        using var scope = _provider.CreateScope();
        scope.ServiceProvider.GetRequiredService<AlbumContext>().Database.EnsureCreated();

        _mediaPool.ResolvePath(Arg.Any<TrackEntity>()).Returns(ci => ((TrackEntity)ci[0]).FilePath);
    }

    public void Dispose()
    {
        _provider.Dispose();
        _connection.Dispose();
    }

    private AlbumTrackSource NewSource() =>
        new(_provider.GetRequiredService<IServiceScopeFactory>(), _mediaPool);

    private async Task<TrackEntity> SeedTrackAsync()
    {
        var album = new AlbumEntity("Paranoid", "Black Sabbath", 1970);
        var track = new TrackEntity("Black Sabbath/Paranoid/01.flac")
        {
            AlbumId = album.Id, Name = "War Pigs", Index = 1, DiscNumber = 1
        };
        album.Tracks.Add(track);

        using var scope = _provider.CreateScope();
        await scope.ServiceProvider.GetRequiredService<IAlbumRepository>().AddOrUpdateAsync(album);
        await scope.ServiceProvider.GetRequiredService<IUnitOfWork<AlbumContext>>().SaveChangesAsync();
        return track;
    }

    [Fact]
    public async Task ResolveAsync_populates_album_and_artist_for_display()
    {
        var track = await SeedTrackAsync();

        var resolved = await NewSource().ResolveAsync(track.Id.ToString());

        var described = Assert.IsAssignableFrom<IDescribedTrack>(resolved);
        Assert.Equal("War Pigs", described.Name);
        Assert.Equal("Paranoid", described.AlbumName);
        Assert.Equal("Black Sabbath", described.ArtistName);
    }

    [Fact]
    public async Task ResolveAsync_unknown_id_returns_null()
    {
        Assert.Null(await NewSource().ResolveAsync(Aurena.Core.TypedIds.TrackId.Generate().ToString()));
    }
}

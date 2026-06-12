using AudioTransformation.Plugin.Data.Repository;
using AudioTransformation.Plugin.Encoding;
using Audora.Infrastructure.Data;
using Audora.UI;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace AudioTransformation.Plugin.Tests;

// EncodingProfileService maps between the EncodingProfile entity and the UI-facing EncodingProfileItem
// over the real (in-memory) EncodingProfileRepository. These tests pin that mapping and the CRUD
// round-trips through a scoped ServiceProvider, mirroring how the service resolves its repo per call.
public sealed class EncodingProfileServiceTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly ServiceProvider _provider;

    public EncodingProfileServiceTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:;Foreign Keys=False");
        _connection.Open();

        var services = new ServiceCollection();
        services.AddDbContext<EncodingProfileContext>(o => o.UseSqlite(_connection));
        services.AddScoped<EncodingProfileRepository>();
        services.AddUnitOfWork<EncodingProfileContext>();
        _provider = services.BuildServiceProvider();

        using var scope = _provider.CreateScope();
        scope.ServiceProvider.GetRequiredService<EncodingProfileContext>().Database.EnsureCreated();
    }

    public void Dispose()
    {
        _provider.Dispose();
        _connection.Dispose();
    }

    private EncodingProfileService CreateService()
    {
        return new EncodingProfileService(_provider.GetRequiredService<IServiceScopeFactory>());
    }

    [Fact]
    public async Task Add_PersistsAndReturnsMappedItemWithId()
    {
        // Act
        var item = await CreateService().AddAsync("CD Rip", EncodingFormat.Flac, "{\"q\":5}");

        // Assert
        Assert.NotEqual(Guid.Empty, item.Id);
        Assert.Equal("CD Rip", item.Name);
        Assert.Equal(EncodingFormat.Flac, item.Format);
        Assert.Equal("{\"q\":5}", item.Data);
    }

    [Fact]
    public async Task GetAll_ReturnsMappedItems()
    {
        // Arrange
        var service = CreateService();
        await service.AddAsync("A", EncodingFormat.Mp3, "a");
        await service.AddAsync("B", EncodingFormat.Ogg, "b");

        // Act
        var items = await service.GetAllAsync();

        // Assert
        Assert.Equal(2, items.Count);
        Assert.Contains(items, i => i is { Name: "A", Format: EncodingFormat.Mp3 });
        Assert.Contains(items, i => i is { Name: "B", Format: EncodingFormat.Ogg });
    }

    [Fact]
    public async Task Update_ChangesStoredValues()
    {
        // Arrange
        var service = CreateService();
        var item = await service.AddAsync("Old", EncodingFormat.Flac, "old");
        item.Name = "New";
        item.Format = EncodingFormat.Aac;
        item.Data = "new";

        // Act
        await service.UpdateAsync(item);

        // Assert
        var loaded = (await service.GetAllAsync()).Single();
        Assert.Equal("New", loaded.Name);
        Assert.Equal(EncodingFormat.Aac, loaded.Format);
        Assert.Equal("new", loaded.Data);
    }

    [Fact]
    public async Task Delete_RemovesProfile()
    {
        // Arrange
        var service = CreateService();
        var item = await service.AddAsync("Doomed", EncodingFormat.Flac, "x");

        // Act
        await service.DeleteAsync(item.Id);

        // Assert
        Assert.Empty(await service.GetAllAsync());
    }
}

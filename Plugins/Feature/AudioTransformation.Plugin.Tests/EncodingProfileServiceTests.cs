// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using AudioTransformation.Plugin.Data.Repository;
using AudioTransformation.Plugin.Encoding;
using AudioTransformation.Plugin.Encoding.Formats.Aac;
using AudioTransformation.Plugin.Encoding.Formats.Aiff;
using AudioTransformation.Plugin.Encoding.Formats.Flac;
using AudioTransformation.Plugin.Encoding.Formats.WavPack;
using Aurena.Infrastructure.Data;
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
        => new(_provider.GetRequiredService<IServiceScopeFactory>(), [new FlacFormatDescriptor()]);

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

    // The extension lives here because submitters need it: every destination path is computed before the
    // encode node runs, and the submitters (CD rip, collection export) sit outside this plugin.
    [Fact]
    public void FileExtensionFor_UsesTheFormatDescriptor()
    {
        // Arrange
        var profile = new EncodingProfileItem
        {
            Format = EncodingFormat.Flac
        };

        // Act / Assert
        Assert.Equal("flac", CreateService().FileExtensionFor(profile));
    }

    // Only the FLAC descriptor is registered above, so MP3 has none. Refusing beats every available
    // fallback: the enum name is wrong for AAC (its descriptor says "m4a"), and the encoder's old wavenc
    // substitution meant asking for MP3 and quietly receiving a WAV. A format we cannot encode should not
    // yield a file name for anything downstream to proceed with.
    [Fact]
    public void FileExtensionFor_Refuses_WhenNoDescriptorIsRegistered()
    {
        // Arrange
        var profile = new EncodingProfileItem
        {
            Format = EncodingFormat.Mp3
        };

        // Act / Assert
        Assert.Throws<InvalidOperationException>(() => CreateService().FileExtensionFor(profile));
    }

    // The pairing that matters: the name comes from the descriptor, so the bytes and the extension cannot
    // disagree. AAC is the case a format-name fallback would have got wrong.
    [Fact]
    public void FileExtensionFor_UsesTheDescriptorsExtension_NotTheFormatName()
    {
        // Arrange
        var service = new EncodingProfileService(
            _provider.GetRequiredService<IServiceScopeFactory>(), [new AacFormatDescriptor()]);

        // Act / Assert
        Assert.Equal("m4a", service.FileExtensionFor(new EncodingProfileItem
        {
            Format = EncodingFormat.Aac
        }));
    }

    [Theory]
    [InlineData("Aiff", "audio/aiff")]
    [InlineData("WavPack", "audio/x-wavpack")]
    [InlineData("Flac", "audio/flac")]
    public void StreamingContentTypeFor_ReturnsTheFormatsOwnContentType(string format, string expected)
    {
        var service = new EncodingProfileService(
            _provider.GetRequiredService<IServiceScopeFactory>(),
            [new FlacFormatDescriptor(), new AiffFormatDescriptor(), new WavPackFormatDescriptor()]);

        Assert.Equal(expected, service.StreamingContentTypeFor(new EncodingProfileItem { Format = Enum.Parse<EncodingFormat>(format) }));
    }

    [Fact]
    public async Task Find_ReturnsTheProfileWithThatId()
    {
        var service = CreateService();
        await service.AddAsync("A", EncodingFormat.Flac, "a");
        var b = await service.AddAsync("B", EncodingFormat.Flac, "b");

        var found = await service.FindAsync(b.Id);

        Assert.Equal("B", found?.Name);
    }

    [Fact]
    public async Task Find_UnknownId_ReturnsNull()
        => Assert.Null(await CreateService().FindAsync(Guid.NewGuid()));
}
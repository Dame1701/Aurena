// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Text.Json;
using Albums.Plugin.Albums;
using Albums.Plugin.Data.Repository;
using Aurena.Core;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using AlbumEntity = Albums.Plugin.Data.Models.Album;

namespace Albums.Plugin.Tests;

// The relocation's copy step moves the files an album owns: its own files plus any sub-folder holding no
// audio (scans, artwork). A sub-folder holding audio is a separate album, so it stays where it is — moving it
// would leave that album's tracks pointing at files the clean-up then deletes.
public sealed class AlbumRelocateDescriptorProviderTests : IDisposable
{
    private readonly IMediaPoolService _mediaPools = Substitute.For<IMediaPoolService>();
    private readonly IAlbumStoreDouble _repository = Substitute.For<IAlbumStoreDouble>();
    private readonly string _root;

    public AlbumRelocateDescriptorProviderTests()
    {
        _root = Path.Combine(Path.GetTempPath(), $"aurena-relocate-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_root);
        _mediaPools.Resolve(Arg.Any<Aurena.Core.TypedIds.MediaPoolId>(), Arg.Any<string>())
            .Returns(ci => Path.Combine(_root, ci.ArgAt<string>(1).Replace('/', Path.DirectorySeparatorChar)));
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, true);
        }
    }

    [Fact]
    public async Task Resolve_LeavesASubFolderHoldingAnotherAlbumBehind()
    {
        // Arrange — "Artist" holds a stray single (so it is an album) and a real album beneath it.
        var album = AlbumAt("Artist");
        Seed("Artist/single.mp3", "Artist/Album/01.flac");

        // Act
        var sources = await ResolveSourcesAsync(album, "New Artist/Singles");

        // Assert
        Assert.Equal([Path.Combine(_root, "Artist", "single.mp3")], sources);
    }

    [Fact]
    public async Task Resolve_MovesASubFolderHoldingNoAudio_KeepingItsStructure()
    {
        // Arrange
        var album = AlbumAt("Artist/Album");
        Seed("Artist/Album/01.flac", "Artist/Album/Scans/back.jpg");

        // Act
        var mappings = await ResolveAsync(album, "Artist/Renamed");

        // Assert
        Assert.Contains(
            new(Path.Combine(_root, "Artist", "Album", "Scans", "back.jpg"),
                Path.Combine(_root, "Artist", "Renamed", "Scans", "back.jpg")),
            mappings);
    }

    private AlbumEntity AlbumAt(string relativeDirectory)
    {
        var album = new AlbumEntity("Album", "Artist", 2000) { DirectoryPath = relativeDirectory };
        _repository.GetAlbumByIdReadOnlyAsync(album.Id).Returns(album);
        return album;
    }

    private void Seed(params string[] relativeFiles)
    {
        foreach (var relative in relativeFiles)
        {
            var path = Path.Combine(_root, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, "content");
        }
    }

    private async Task<IReadOnlyList<Aurena.Workflow.Abstractions.WorkflowFileMapping>> ResolveAsync(
        AlbumEntity album, string targetDirRelative)
    {
        var provider = new AlbumRelocateDescriptorProvider(ScopeFactoryReturning(_repository), _mediaPools);
        var payload = JsonSerializer.Serialize(new AlbumRelocatePayload(album.Id, targetDirRelative));
        return await provider.Create(payload).ResolveAsync(CancellationToken.None);
    }

    private async Task<IReadOnlyList<string>> ResolveSourcesAsync(AlbumEntity album, string targetDirRelative)
        => (await ResolveAsync(album, targetDirRelative)).Select(m => m.SourcePath).ToList();

    private static IServiceScopeFactory ScopeFactoryReturning(IAlbumStoreDouble repository)
    {
        var provider = Substitute.For<IServiceProvider>();
        provider.GetService(typeof(IAlbumReader)).Returns(repository);
        provider.GetService(typeof(IAlbumWriter)).Returns(repository);
        var scope = Substitute.For<IServiceScope>();
        scope.ServiceProvider.Returns(provider);
        var factory = Substitute.For<IServiceScopeFactory>();
        factory.CreateScope().Returns(scope);
        return factory;
    }
}

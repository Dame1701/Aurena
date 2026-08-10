// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using System.Text.Json;
using Albums.Plugin.Data.Models;
using Albums.Plugin.Data.Repository;
using Aurena.Core;
using Aurena.Core.TypedIds;
using Aurena.Workflow.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace Albums.Plugin.Albums;

/// <summary>The copy node's payload for an album relocation: which album, and the pool-relative target folder.</summary>
internal sealed record AlbumRelocatePayload(AlbumId AlbumId, string TargetDirRelative);

/// <summary>
///     Supplies the generic file-copy node with an album's relocation file set (§7): every file under the
///     album's <i>current</i> folder mapped into the new target folder, preserving sub-structure — the same
///     enumeration the old synchronous <c>AlbumFolderSyncService.SyncFolderAsync</c> did. The engine's copy
///     node consumes this through the neutral contract; the dependency runs Album → contract, never the reverse.
/// </summary>
internal sealed class AlbumRelocateDescriptorProvider(
    IServiceScopeFactory scopeFactory,
    IMediaPoolService mediaPoolService) : IFileCollectionDescriptorProvider
{
    public const string DescriptorKey = "album-relocate";

    public string Key => DescriptorKey;

    public IFileCollectionDescriptor Create(string payloadJson)
    {
        var payload = JsonSerializer.Deserialize<AlbumRelocatePayload>(payloadJson)
                      ?? throw new InvalidOperationException($"'{payloadJson}' is not a valid album relocate payload.");
        return new AlbumRelocateDescriptor(payload, scopeFactory, mediaPoolService);
    }

    private sealed class AlbumRelocateDescriptor(
        AlbumRelocatePayload payload,
        IServiceScopeFactory scopeFactory,
        IMediaPoolService mediaPoolService) : IFileCollectionDescriptor
    {
        public async ValueTask<IReadOnlyList<WorkflowFileMapping>> ResolveAsync(CancellationToken cancellationToken)
        {
            // The album's pointer still points at the old folder (the pointer flips only after this copy), so
            // its DirectoryPath is the source; resolve the file set at execution time (§5.1).
            Album? album;
            using (var scope = scopeFactory.CreateScope())
            {
                album = await scope.ServiceProvider.GetRequiredService<IAlbumRepository>()
                    .GetAlbumByIdReadOnlyAsync(payload.AlbumId);
            }

            if (album is null)
            {
                return [];
            }

            var oldDir = mediaPoolService.Resolve(album.MediaPoolId, album.DirectoryPath);
            var targetDir = mediaPoolService.Resolve(album.MediaPoolId, payload.TargetDirRelative);
            if (!Directory.Exists(oldDir))
            {
                return [];
            }

            return Directory
                .EnumerateFiles(oldDir, "*", SearchOption.AllDirectories)
                .Select(source => new WorkflowFileMapping(
                    source, Path.Combine(targetDir, Path.GetRelativePath(oldDir, source))))
                .ToList();
        }
    }
}
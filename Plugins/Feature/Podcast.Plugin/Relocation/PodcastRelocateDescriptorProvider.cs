// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Text.Json;
using Aurena.Core;
using Aurena.Core.TypedIds;
using Aurena.Workflow.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Podcast.Plugin.Data.Models;
using Podcast.Plugin.Data.Repository;
using Podcast.Plugin.Shared;

namespace Podcast.Plugin.Relocation;

/// <summary>The copy node's payload for a feed relocation: which feed, and the pool it is moving to.</summary>
internal sealed record PodcastRelocatePayload(Guid FeedId, MediaPoolId NewPoolId);

/// <summary>
///     Supplies the generic file-copy node with a feed's relocation file set: every file under the feed's
///     <i>current</i> download folder mapped into the same layout under the new pool — the same enumeration the
///     old <c>FileCopyService.CopyDirectoryAsync</c> did. The engine's copy node consumes this through the
///     neutral contract; the dependency runs Podcast → contract, never the reverse.
/// </summary>
internal sealed class PodcastRelocateDescriptorProvider(
    IServiceScopeFactory scopeFactory,
    IMediaPoolService mediaPoolService) : IFileCollectionDescriptorProvider
{
    public const string DescriptorKey = "podcast-relocate";

    public string Key => DescriptorKey;

    public IFileCollectionDescriptor Create(string payloadJson)
    {
        var payload = JsonSerializer.Deserialize<PodcastRelocatePayload>(payloadJson)
                      ?? throw new InvalidOperationException($"'{payloadJson}' is not a valid podcast relocate payload.");
        return new PodcastRelocateDescriptor(payload, scopeFactory, mediaPoolService);
    }

    private sealed class PodcastRelocateDescriptor(
        PodcastRelocatePayload payload,
        IServiceScopeFactory scopeFactory,
        IMediaPoolService mediaPoolService) : IFileCollectionDescriptor
    {
        public async ValueTask<IReadOnlyList<WorkflowFileMapping>> ResolveAsync(CancellationToken cancellationToken)
        {
            // The feed's DownloadPoolId still points at the old pool (it flips only after this copy), so resolve
            // the source from it at execution time (§5.1).
            PodcastFeed? feed;
            using (var scope = scopeFactory.CreateScope())
            {
                feed = await scope.ServiceProvider.GetRequiredService<IPodcastRepository>()
                    .GetFeedAsync(payload.FeedId, cancellationToken);
            }

            // No feed, or nothing downloaded yet (no old pool) → nothing to copy; the pointer flip still runs.
            if (feed?.DownloadPoolId is not { } oldPoolId)
            {
                return [];
            }

            var relative = PodcastPaths.FeedDirRelative(payload.FeedId);
            var oldDir = mediaPoolService.Resolve(oldPoolId, relative);
            var newDir = mediaPoolService.Resolve(payload.NewPoolId, relative);
            if (!Directory.Exists(oldDir))
            {
                return [];
            }

            return Directory
                .EnumerateFiles(oldDir, "*", SearchOption.AllDirectories)
                .Select(source => new WorkflowFileMapping(
                    source, Path.Combine(newDir, Path.GetRelativePath(oldDir, source))))
                .ToList();
        }
    }
}
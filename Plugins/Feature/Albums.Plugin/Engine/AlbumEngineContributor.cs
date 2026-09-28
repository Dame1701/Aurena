// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Aurena.Core;
using Aurena.Core.MessageBus;
using Aurena.Core.Services;
using Microsoft.Extensions.Logging;

namespace Albums.Plugin.Engine;

internal sealed class AlbumEngineContributor(
    IAudioRuntime runtime,
    IPcmBusFormat busFormat,
    IMemoryMessageBus messageBus,
    ILoggerFactory loggerFactory)
    : IEngineContributor
{
    // *Is* the Core scan filter, not a copy of it: FileTypes.MusicExtensions decides what the shared
    // directory walk hands this plugin, so an extension listed there and not here is imported as a track
    // with no engine to play it (RoutingMediaPlayerEngine falls back to the silent dummy — how `mp4` came
    // to be scanned but unplayable). Internal so the badge catalogue (AlbumBadgeContributor) derives its
    // file-format badges from the very set the engine scans.
    internal static IReadOnlySet<string> SupportedExtensions => FileTypes.MusicExtensions;

    public IReadOnlySet<string> Extensions => SupportedExtensions;

    public IMediaPlayerEngine CreateEngine()
        => new AlbumMediaPlayerEngine(
            runtime, busFormat, messageBus, loggerFactory.CreateLogger<AlbumMediaPlayerEngine>());
}
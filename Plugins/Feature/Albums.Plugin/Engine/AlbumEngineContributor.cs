// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Aurena.Core.Services;
using Microsoft.Extensions.Logging;

namespace Albums.Plugin.Engine;

internal sealed class AlbumEngineContributor(IAudioRuntime runtime, ILoggerFactory loggerFactory) : IEngineContributor
{
    // Internal so the badge catalogue (AlbumBadgeContributor) derives its file-format badges from the very set
    // the engine scans — the catalogue can never drift from what actually imports.
    internal static readonly IReadOnlySet<string> SupportedExtensions =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "mp3",
            "flac",
            "ogg",
            "m4a",
            "aac",
            "wav",
            "wma",
            "opus"
        };

    public IReadOnlySet<string> Extensions => SupportedExtensions;

    public IMediaPlayerEngine CreateEngine()
        => new AlbumMediaPlayerEngine(runtime, loggerFactory.CreateLogger<AlbumMediaPlayerEngine>());
}
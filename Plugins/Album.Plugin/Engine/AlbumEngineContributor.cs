// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.Services;
using Audora.Infrastructure.Services;
using Microsoft.Extensions.Logging;

namespace Album.Plugin.Engine;

internal sealed class AlbumEngineContributor : IEngineContributor
{
    private static readonly IReadOnlySet<string> SupportedExtensions =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "mp3", "flac", "ogg", "m4a", "aac", "wav", "wma", "opus"
        };

    private readonly ILoggerFactory _loggerFactory;

    private readonly GStreamerRuntime _runtime;

    public AlbumEngineContributor(GStreamerRuntime runtime, ILoggerFactory loggerFactory)
    {
        _runtime = runtime;
        _loggerFactory = loggerFactory;
    }

    public IReadOnlySet<string> Extensions => SupportedExtensions;

    public IMediaPlayerEngine CreateEngine()
    {
        return new AlbumMediaPlayerEngine(_runtime, _loggerFactory.CreateLogger<AlbumMediaPlayerEngine>());
    }
}
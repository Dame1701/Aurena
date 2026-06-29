// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.Services;
using Microsoft.Extensions.Logging;

namespace Album.Plugin.Engine;

internal sealed class AlbumEngineContributor : IEngineContributor
{
    private static readonly IReadOnlySet<string> SupportedExtensions =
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

    private readonly ILoggerFactory _loggerFactory;

    private readonly IAudioRuntime _runtime;

    public AlbumEngineContributor(IAudioRuntime runtime, ILoggerFactory loggerFactory)
    {
        _runtime = runtime;
        _loggerFactory = loggerFactory;
    }

    public IReadOnlySet<string> Extensions => SupportedExtensions;

    public IMediaPlayerEngine CreateEngine()
        => new AlbumMediaPlayerEngine(_runtime, _loggerFactory.CreateLogger<AlbumMediaPlayerEngine>());
}
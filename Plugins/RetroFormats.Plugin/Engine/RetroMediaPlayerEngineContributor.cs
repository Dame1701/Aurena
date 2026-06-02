// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.Services;
using Microsoft.Extensions.Logging;
using RetroFormats.Plugin.Registry;
using RetroFormats.Plugin.Settings;

namespace RetroFormats.Plugin.Engine;

internal sealed class RetroMediaPlayerEngineContributor(
    RetroAgentRegistry registry,
    RetroFormatsSettings settings,
    ILoggerFactory loggerFactory) : IEngineContributor
{
    public IReadOnlySet<string> Extensions => registry.Extensions;

    public IMediaPlayerEngine CreateEngine()
    {
        return new RetroMediaPlayerEngine(
            loggerFactory.CreateLogger<RetroMediaPlayerEngine>(),
            registry,
            settings);
    }
}
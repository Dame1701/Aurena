// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Aurena.Core;
using Aurena.Core.MessageBus;
using Aurena.Core.Services;
using Microsoft.Extensions.Logging;
using RetroFormats.Plugin.Registry;
using RetroFormats.Plugin.Settings;

namespace RetroFormats.Plugin.Engine;

internal sealed class RetroMediaPlayerEngineContributor(
    RetroAgentRegistry registry,
    IPcmBusFormat busFormat,
    RetroFormatsSettings settings,
    IMemoryMessageBus messageBus,
    ILoggerFactory loggerFactory) : IEngineContributor
{
    public IReadOnlySet<string> Extensions => registry.Extensions;

    public IMediaPlayerEngine CreateEngine()
        => new RetroMediaPlayerEngine(
            loggerFactory.CreateLogger<RetroMediaPlayerEngine>(),
            registry,
            busFormat,
            settings,
            messageBus);
}
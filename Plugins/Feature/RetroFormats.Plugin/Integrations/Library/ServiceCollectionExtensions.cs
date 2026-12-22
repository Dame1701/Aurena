// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.MediaLibrary;
using Aurena.Core.Streaming;
using Microsoft.Extensions.DependencyInjection;

namespace RetroFormats.Plugin.Integrations.Library;

internal static class ServiceCollectionExtensions
{
    public static void AddLibrarySource(this IServiceCollection services)
    {
        // Browsing (Phase 2) and streaming (Phase 3): retro shows up as a library, and can be synthesised to
        // PCM for the transcoding stream path when GStreamer can't decode the tune.
        services.AddSingleton<ILibrarySource, RetroLibrarySource>();
        services.AddSingleton<IDecodableSourceProvider, RetroDecodableSourceProvider>();
    }
}
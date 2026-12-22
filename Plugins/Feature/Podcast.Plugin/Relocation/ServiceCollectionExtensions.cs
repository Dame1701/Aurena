// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Workflow.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace Podcast.Plugin.Relocation;

internal static class ServiceCollectionExtensions
{
    // The feed-relocation workflow: its file-set descriptor for the engine's copy node, plus the submitter the
    // view model calls. The domain nodes it uses (pointer-flip, cleanup) are discovered by the engine at boot
    // by reflection.
    public static IServiceCollection AddRelocationServices(this IServiceCollection services)
        => services
            .AddSingleton<IFileCollectionDescriptorProvider, PodcastRelocateDescriptorProvider>()
            .AddSingleton<IPodcastRelocationService, PodcastRelocationService>();
}
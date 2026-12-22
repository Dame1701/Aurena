// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Aurena.Core.Playback;
using Aurena.OsIntegration;
using Microsoft.Extensions.DependencyInjection;

namespace Aurena;

/// <summary>What the macOS head adds to the shared app.</summary>
internal static class MacPlatform
{
    public static PlatformIntegration Integration { get; } = new()
    {
        BeforeStart = MacGStreamerBootstrap.Ensure,
        RegisterServices = services =>
        {
            services.AddSingleton<INowPlayingBridge, MacNowPlayingBridge>();
            services.AddSingleton<ISleepInhibitor, MacSleepInhibitor>();
        },
        // NSApplication exists by now, so the Dock shows the Aurena icon even when running unbundled.
        FrameworkInitialised = MacDockIcon.TrySetFromAssets
    };
}

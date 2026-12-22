// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Aurena.Core.Playback;
using Aurena.OsIntegration;
using Microsoft.Extensions.DependencyInjection;

namespace Aurena;

/// <summary>What the Linux head adds to the shared app.</summary>
internal static class LinuxPlatform
{
    public static PlatformIntegration Integration { get; } = new()
    {
        RegisterServices = services =>
        {
            services.AddSingleton<INowPlayingBridge, MprisNowPlayingBridge>();
            services.AddSingleton<ISleepInhibitor, LinuxSleepInhibitor>();
        }
    };
}

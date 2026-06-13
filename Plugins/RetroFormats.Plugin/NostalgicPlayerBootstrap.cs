// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Polycode.NostalgicPlayer.Kit.Utility;
using Polycode.NostalgicPlayer.Kit.Utility.Interfaces;
using RetroFormats.Plugin.Settings;
using SimpleInjector;

namespace RetroFormats.Plugin;

internal static class NostalgicPlayerBootstrap
{
    private static bool _initialized;
    private static readonly Lock Lock = new();

    internal static void Initialize(RetroFormatsSettings settings)
    {
        if (_initialized)
        {
            return;
        }

        lock (Lock)
        {
            if (_initialized)
            {
                return;
            }

            var container = new Container();
            container.RegisterInstance<ISettings>(new AurenaSidSettings(settings));
            DependencyInjection.Container = container;
            _initialized = true;
        }
    }
}
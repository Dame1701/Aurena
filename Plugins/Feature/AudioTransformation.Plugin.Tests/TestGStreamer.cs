// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Audio.GStreamer;
using Microsoft.Extensions.Logging.Abstractions;

namespace AudioTransformation.Plugin.Tests;

/// <summary>
///     The one GStreamer runtime the whole test assembly shares, as the host's DI singleton does for the app.
///     Each runtime starts its own GLib main loop, so building one per test would stack loops for no reason.
///     Touching <see cref="Runtime" /> throws where GStreamer cannot be loaded, so guard it the way each test
///     already guards its own GStreamer use.
/// </summary>
internal static class TestGStreamer
{
    private static readonly Lazy<GStreamerRuntime> Shared =
        new(() => new GStreamerRuntime(NullLogger<GStreamerRuntime>.Instance));

    public static GStreamerRuntime Runtime => Shared.Value;
}

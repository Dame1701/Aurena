// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Microsoft.Extensions.DependencyInjection;

namespace Aurena;

/// <summary>
///     What a platform head adds to the shared app for its own operating system. Every member is optional: a
///     head that adds nothing gets the null now-playing and sleep services and runs without them.
///     <para>
///         Public because the heads are its consumers; the app itself only reads it, through
///         <c>AurenaHost.Platform</c>.
///     </para>
/// </summary>
public sealed record PlatformIntegration
{
    /// <summary>
    ///     Runs first, before the log directory or the single-instance guard exist, with the command line.
    ///     For work that must happen before anything else in the process — macOS re-executes itself here to
    ///     get GStreamer onto the loader's search path.
    /// </summary>
    public Action<string[]>? BeforeStart { get; init; }

    /// <summary>
    ///     Registers the head's own services (<c>INowPlayingBridge</c>, <c>ISleepInhibitor</c>) ahead of the
    ///     app's, so they win over the null defaults.
    /// </summary>
    public Action<IServiceCollection>? RegisterServices { get; init; }

    /// <summary>
    ///     Runs once Avalonia has finished initialising, when the native application object exists — the
    ///     earliest point at which macOS can set its Dock icon.
    /// </summary>
    public Action? FrameworkInitialised { get; init; }
}

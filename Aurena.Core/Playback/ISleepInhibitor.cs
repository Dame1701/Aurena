// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Core.Playback;

/// <summary>
///     Keeps the machine awake while something is playing. Nothing stops a laptop suspending mid-album
///     today — a lid left open on a long listen is enough.
///     <para>
///         Its own seam rather than part of <see cref="INowPlayingBridge" />, and platform-selected the same
///         way: it is a different question with a different API on every platform (IOKit power assertions,
///         <c>SetThreadExecutionState</c>, the freedesktop inhibit portal), and a platform can gain one
///         without the other. The <i>display</i> is deliberately left free to sleep — this is audio.
///     </para>
/// </summary>
public interface ISleepInhibitor
{
    /// <summary>
    ///     Whether this platform can actually hold the machine awake. False for the null implementation, and
    ///     the reason the settings UI can explain itself rather than offering a switch that does nothing.
    /// </summary>
    bool IsSupported { get; }

    /// <summary>Hold the machine awake. Idempotent — a second call while already held does nothing.</summary>
    void Acquire();

    /// <summary>
    ///     Let it sleep again. Idempotent, and best-effort by nature: the assertion is process-scoped, so a
    ///     process that dies drops it anyway.
    /// </summary>
    void Release();
}

// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Audio.GStreamer.Native;

namespace Aurena.Audio.GStreamer;

/// <summary>
///     Builds the element the pipeline ends in.
///     <para>
///         A seam because the last element is the one place the platforms genuinely differ. macOS reaches a
///         chosen rate by writing the device's shared rate and keeps an ordinary sink; Windows and Linux
///         cannot, and reach it by opening the device exclusively at that rate — a different element, with
///         different properties, that locks everything else out while it is open.
///     </para>
/// </summary>
internal interface IAudioSinkFactory
{
    /// <summary>
    ///     The sink to play through. <paramref name="exclusiveRate" /> above zero asks for exclusive use of
    ///     the device at that rate; zero asks for the ordinary shared sink. A factory that cannot open
    ///     exclusively ignores the rate and returns the shared sink, which plays — the caller finds out from
    ///     <see cref="SupportsExclusive" /> rather than by being handed something that does not work.
    /// </summary>
    GstElement Create(string? deviceName, int exclusiveRate);

    /// <summary>Whether this platform has an exclusive path at all.</summary>
    bool SupportsExclusive { get; }
}

// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace AudioTransformation.Plugin.Tests;

/// <summary>
///     A <see cref="FactAttribute" /> that reports the test as <em>skipped</em> where GStreamer cannot be
///     loaded (a Windows machine without the runtime throws <see cref="DllNotFoundException" />). Skipping
///     rather than failing keeps a box without GStreamer green, and rather than an early return keeps the
///     run honest: a test that could not run is never reported as one that passed.
/// </summary>
internal sealed class GStreamerFactAttribute : FactAttribute
{
    internal static readonly Lazy<bool> Available = new(Probe);

    public GStreamerFactAttribute()
    {
        if (!Available.Value)
        {
            Skip = "GStreamer cannot be loaded on this machine";
        }
    }

    private static bool Probe()
    {
        try
        {
            _ = TestGStreamer.Runtime;
            return true;
        }
        catch
        {
            return false;
        }
    }
}


/// <summary>A <see cref="TheoryAttribute" /> that is skipped, like <see cref="GStreamerFactAttribute" />, where GStreamer cannot be loaded.</summary>
internal sealed class GStreamerTheoryAttribute : TheoryAttribute
{
    public GStreamerTheoryAttribute()
    {
        if (!GStreamerFactAttribute.Available.Value)
        {
            Skip = "GStreamer cannot be loaded on this machine";
        }
    }
}

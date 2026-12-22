// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Core;

// Conversions between a PCM byte count and wall-clock time, so a provider can derive playback position
// from the bytes it has handed out off a single ruler. The sample encoding is part of the ruler — a byte
// count only means a duration once you know how wide a sample is — so the byte conversions take the
// PcmFormat the count was measured in. Frame counts are encoding-independent and take only the rate.
public static class PcmTiming
{
    public static long BytesForTime(TimeSpan time, PcmFormat format)
    {
        var seconds = time.TotalSeconds;
        if (seconds <= 0 || !format.IsValid)
        {
            return 0;
        }

        return (long)(seconds * format.BytesPerSecond);
    }

    public static TimeSpan TimeForBytes(long bytes, PcmFormat format)
    {
        if (bytes <= 0 || !format.IsValid)
        {
            return TimeSpan.Zero;
        }

        return TimeSpan.FromSeconds((double)bytes / format.BytesPerSecond);
    }

    // Per-channel sample frames between two times — the budget for a fast-forward render that
    // discards audio to advance playback from one position to a later one. Never negative.
    // Encoding-independent: a frame is a frame whatever width its samples are.
    public static long FramesBetween(TimeSpan from, TimeSpan to, int sampleRate)
    {
        if (sampleRate <= 0)
        {
            return 0;
        }

        var frames = (long)((to - from).TotalSeconds * sampleRate);
        return frames > 0 ? frames : 0;
    }
}

// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Audora.Core;

// Conversions between a PCM byte count and wall-clock time for interleaved 16-bit audio, so a
// provider can derive playback position from the bytes it has handed out off a single ruler.
public static class PcmTiming
{
    private const int BytesPerSample = sizeof(short);

    public static long BytesForTime(TimeSpan time, int sampleRate, int channelCount)
    {
        var seconds = time.TotalSeconds;
        if (seconds <= 0 || sampleRate <= 0 || channelCount <= 0)
        {
            return 0;
        }

        return (long)(seconds * sampleRate * channelCount * BytesPerSample);
    }

    public static TimeSpan TimeForBytes(long bytes, int sampleRate, int channelCount)
    {
        var bytesPerSecond = sampleRate * channelCount * BytesPerSample;
        if (bytes <= 0 || bytesPerSecond <= 0)
        {
            return TimeSpan.Zero;
        }

        return TimeSpan.FromSeconds((double)bytes / bytesPerSecond);
    }

    // Per-channel sample frames between two times — the budget for a fast-forward render that
    // discards audio to advance playback from one position to a later one. Never negative.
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

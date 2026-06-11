// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace AudioTransformation.Plugin.TrackSplitter.Services;

// The pure DSP behind silence detection, lifted out of SilenceDetectionService's GStreamer pull loop
// so the windowing math is unit-testable without a pipeline. Mono F32 PCM samples are pushed in via
// Process (streaming-preserving — the service feeds each decoded buffer); OnEndOfStream flushes the
// trailing partial windows and an open silence region. RMS is computed over 100 ms windows (silence
// detection) and peaks over 10 ms windows (waveform display), exactly as the original did.
internal sealed class SilenceAnalyzer
{
    private readonly int _sampleRate;
    private readonly double _thresholdDb;
    private readonly TimeSpan _minimumSilenceDuration;
    private readonly int _windowSamples;
    private readonly int _waveformWindowSamples;

    private readonly float[] _sampleBuffer;
    private readonly float[] _waveformBuffer;
    private readonly List<(TimeSpan Start, TimeSpan End)> _silenceRegions = [];
    private readonly List<float> _peaks = [];

    private int _accumulated;
    private int _waveformAccumulated;
    private TimeSpan _samplePosition;
    private TimeSpan? _silenceStart;

    public SilenceAnalyzer(int sampleRate, double thresholdDb, TimeSpan minimumSilenceDuration)
    {
        _sampleRate = sampleRate;
        _thresholdDb = thresholdDb;
        _minimumSilenceDuration = minimumSilenceDuration;
        _windowSamples = sampleRate / 10; // 100 ms
        _waveformWindowSamples = sampleRate / 100; // 10 ms
        _sampleBuffer = new float[_windowSamples];
        _waveformBuffer = new float[_waveformWindowSamples];
    }

    // How far through the audio the silence windows have advanced (drives progress reporting).
    public TimeSpan Position => _samplePosition;

    public float[] WaveformPeaks => _peaks.ToArray();

    // Split points sit at the midpoint of each detected silence region, in time order.
    public IReadOnlyList<TimeSpan> SplitPoints =>
        _silenceRegions
            .Select(r => r.Start + TimeSpan.FromTicks((r.End - r.Start).Ticks / 2))
            .OrderBy(t => t)
            .ToList();

    public void Process(ReadOnlySpan<float> samples)
    {
        foreach (var pcm in samples)
        {
            // Waveform peak window (10 ms).
            _waveformBuffer[_waveformAccumulated++] = pcm;
            if (_waveformAccumulated >= _waveformWindowSamples)
            {
                _peaks.Add(ComputePeak(_waveformBuffer, _waveformAccumulated));
                _waveformAccumulated = 0;
            }

            // Silence detection window (100 ms).
            _sampleBuffer[_accumulated++] = pcm;
            if (_accumulated >= _windowSamples)
            {
                FlushWindow(_sampleBuffer, _accumulated);
                _accumulated = 0;
                _samplePosition += TimeSpan.FromSeconds(_windowSamples / (double)_sampleRate);
            }
        }
    }

    // Flushes the trailing partial windows and closes an open silence region at the file's end.
    public void OnEndOfStream(TimeSpan totalDuration)
    {
        if (_waveformAccumulated > 0)
        {
            _peaks.Add(ComputePeak(_waveformBuffer, _waveformAccumulated));
            _waveformAccumulated = 0;
        }

        if (_accumulated > 0)
        {
            FlushWindow(_sampleBuffer, _accumulated);
            _accumulated = 0;
        }

        if (_silenceStart.HasValue && totalDuration > TimeSpan.Zero)
        {
            _silenceRegions.Add((_silenceStart.Value, totalDuration));
            _silenceStart = null;
        }
    }

    private void FlushWindow(float[] samples, int count)
    {
        var rms = ComputeRmsDb(samples, count);
        var isSilent = rms <= _thresholdDb;

        if (isSilent && _silenceStart is null)
        {
            _silenceStart = _samplePosition;
        }
        else if (!isSilent && _silenceStart is not null)
        {
            if (_samplePosition - _silenceStart.Value >= _minimumSilenceDuration)
            {
                _silenceRegions.Add((_silenceStart.Value, _samplePosition));
            }

            _silenceStart = null;
        }
    }

    // ─── Pure helpers ─────────────────────────────────────────────────────────

    public static float ComputePeak(float[] samples, int count)
    {
        var peak = 0f;
        for (var i = 0; i < count; i++)
        {
            var abs = Math.Abs(samples[i]);
            if (abs > peak)
            {
                peak = abs;
            }
        }

        return peak;
    }

    public static double ComputeRmsDb(float[] samples, int count)
    {
        if (count == 0)
        {
            return double.MinValue;
        }

        var sumSq = 0.0;
        for (var i = 0; i < count; i++)
        {
            sumSq += (double)samples[i] * samples[i];
        }

        var rms = Math.Sqrt(sumSq / count);
        return rms > 0 ? 20.0 * Math.Log10(rms) : double.MinValue;
    }

    /// <summary>
    ///     Removes split points that would produce a track shorter than
    ///     <paramref name="minTrackDuration" />.  Uses a greedy forward pass: walk the
    ///     segments left-to-right, accumulating duration until the threshold is met before
    ///     accepting the next split.  The final segment (trailing the last kept split) is
    ///     also checked; if it is too short the last split point is dropped so the short
    ///     tail is merged into the previous track.
    /// </summary>
    public static List<TimeSpan> ApplyMinTrackDuration(
        List<TimeSpan> splitPoints,
        TimeSpan totalDuration,
        TimeSpan minTrackDuration)
    {
        if (minTrackDuration <= TimeSpan.Zero || splitPoints.Count == 0)
        {
            return splitPoints;
        }

        var result = new List<TimeSpan>(splitPoints.Count);
        var segmentStart = TimeSpan.Zero;

        foreach (var split in splitPoints.OrderBy(t => t))
        {
            if (split - segmentStart >= minTrackDuration)
            {
                result.Add(split);
                segmentStart = split;
            }
            // Otherwise this split would create a segment that's too short — skip it.
        }

        // If the tail after the last kept split is shorter than the threshold, drop that
        // split point so the tail merges back into the preceding track.
        while (result.Count > 0 && totalDuration - result[^1] < minTrackDuration)
        {
            result.RemoveAt(result.Count - 1);
        }

        return result;
    }
}

// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using AudioTransformation.Plugin.TrackSplitter;

namespace AudioTransformation.Plugin.Tests;

// Behavioural coverage of the silence-detection DSP extracted from SilenceDetectionService's GStreamer
// loop. Synthetic mono F32 PCM is pushed through the analyzer and the resulting split points / waveform
// peaks are asserted — no pipeline. Plus the pure RMS/peak/min-track-duration helpers.
public sealed class SilenceAnalyzerTests
{
    private const int Rate = 44100;
    private const int WindowSamples = Rate / 10; // 100 ms silence window
    private const int WaveformWindowSamples = Rate / 100; // 10 ms peak window

    // Builds a signal where each value fills one 100 ms silence window (loud = amplitude, silent = 0).
    private static float[] Windows(params float[] perWindowAmplitude)
    {
        var samples = new float[perWindowAmplitude.Length * WindowSamples];
        for (var w = 0; w < perWindowAmplitude.Length; w++)
        {
            for (var i = 0; i < WindowSamples; i++)
            {
                samples[w * WindowSamples + i] = perWindowAmplitude[w];
            }
        }

        return samples;
    }

    private static SilenceAnalyzer Analyzer(double thresholdDb = -40, double minSilenceMs = 200)
        => new(Rate, thresholdDb, TimeSpan.FromMilliseconds(minSilenceMs));

    // ── Split-point detection ────────────────────────────────────────────────────

    [Fact]
    public void SplitPoint_PlacedAtMidpointOfASilenceRegion()
    {
        // Arrange — loud, then 3 silent windows (300 ms ≥ 200 ms min), then loud.
        var analyzer = Analyzer();
        analyzer.Process(Windows(1f, 0f, 0f, 0f, 1f));

        // Act
        analyzer.OnEndOfStream(TimeSpan.FromMilliseconds(500));

        // Assert — silence spans 100..400 ms; the split sits at its midpoint, 250 ms.
        var split = Assert.Single(analyzer.SplitPoints);
        Assert.Equal(250, split.TotalMilliseconds, 0);
    }

    [Fact]
    public void NoSilence_ProducesNoSplitPoints()
    {
        // Arrange — continuously loud audio.
        var analyzer = Analyzer();
        analyzer.Process(Windows(1f, 1f, 1f, 1f));

        // Act
        analyzer.OnEndOfStream(TimeSpan.FromMilliseconds(400));

        // Assert
        Assert.Empty(analyzer.SplitPoints);
    }

    [Fact]
    public void SilenceShorterThanMinimum_IsNotASplit()
    {
        // Arrange — a single 100 ms silent window, below the 200 ms minimum.
        var analyzer = Analyzer(minSilenceMs: 200);
        analyzer.Process(Windows(1f, 0f, 1f));

        // Act
        analyzer.OnEndOfStream(TimeSpan.FromMilliseconds(300));

        // Assert
        Assert.Empty(analyzer.SplitPoints);
    }

    [Fact]
    public void TrailingSilenceAtEndOfStream_BecomesARegion()
    {
        // Arrange — loud then silence to the end (no closing loud window).
        var analyzer = Analyzer();
        analyzer.Process(Windows(1f, 0f, 0f));

        // Act — EOS closes the open silence region at the file's total duration.
        analyzer.OnEndOfStream(TimeSpan.FromMilliseconds(500));

        // Assert — region spans 100..500 ms → split at 300 ms.
        var split = Assert.Single(analyzer.SplitPoints);
        Assert.Equal(300, split.TotalMilliseconds, 0);
    }

    [Fact]
    public void Position_AdvancesOneHundredMillisecondsPerWindow()
    {
        // Arrange
        var analyzer = Analyzer();

        // Act — three full silence windows.
        analyzer.Process(Windows(0f, 0f, 0f));

        // Assert
        Assert.Equal(300, analyzer.Position.TotalMilliseconds, 0);
    }

    // ── Waveform peaks ───────────────────────────────────────────────────────────

    [Fact]
    public void WaveformPeaks_OneEntryPer10msWindow_HoldingTheWindowPeak()
    {
        // Arrange — exactly two 10 ms windows, the second louder than the first.
        var analyzer = Analyzer();
        var samples = new float[WaveformWindowSamples * 2];
        Array.Fill(samples, 0.3f, 0, WaveformWindowSamples);
        Array.Fill(samples, 0.8f, WaveformWindowSamples, WaveformWindowSamples);

        // Act
        analyzer.Process(samples);
        analyzer.OnEndOfStream(TimeSpan.FromMilliseconds(20));

        // Assert
        Assert.Equal([0.3f, 0.8f], analyzer.WaveformPeaks);
    }

    [Fact]
    public void WaveformPeaks_PartialFinalWindow_IsFlushedAtEndOfStream()
    {
        // Arrange — half a peak window of samples (no full window completes during Process).
        var analyzer = Analyzer();
        var samples = new float[WaveformWindowSamples / 2];
        Array.Fill(samples, 0.6f);

        // Act
        analyzer.Process(samples);
        analyzer.OnEndOfStream(TimeSpan.FromMilliseconds(5));

        // Assert — the trailing partial window still contributes its peak.
        Assert.Equal([0.6f], analyzer.WaveformPeaks);
    }

    // ── Pure helpers: ComputePeak ────────────────────────────────────────────────

    [Fact]
    public void ComputePeak_ReturnsMaxAbsoluteAmplitude()
    {
        Assert.Equal(0.9f, SilenceAnalyzer.ComputePeak([0.1f, -0.9f, 0.3f], 3));
    }

    // ── Pure helpers: ComputeRmsDb ───────────────────────────────────────────────

    [Fact]
    public void ComputeRmsDb_FullScale_IsZeroDb()
    {
        Assert.Equal(0.0, SilenceAnalyzer.ComputeRmsDb([1f, 1f, 1f], 3), 3);
    }

    [Fact]
    public void ComputeRmsDb_HalfScale_IsAboutMinusSixDb()
    {
        // RMS of constant 0.5 → 20*log10(0.5) ≈ -6.02 dB.
        Assert.Equal(-6.02, SilenceAnalyzer.ComputeRmsDb([0.5f, 0.5f, 0.5f], 3), 2);
    }

    [Fact]
    public void ComputeRmsDb_Silence_IsMinValue()
    {
        Assert.Equal(double.MinValue, SilenceAnalyzer.ComputeRmsDb([0f, 0f, 0f], 3));
    }

    [Fact]
    public void ComputeRmsDb_EmptyWindow_IsMinValue()
    {
        Assert.Equal(double.MinValue, SilenceAnalyzer.ComputeRmsDb([], 0));
    }

    // ── Pure helpers: ApplyMinTrackDuration ──────────────────────────────────────

    [Fact]
    public void ApplyMinTrackDuration_ZeroMinimum_ReturnsInputUnchanged()
    {
        var splits = new List<TimeSpan>
        {
            TimeSpan.FromSeconds(10)
        };

        Assert.Same(splits, SilenceAnalyzer.ApplyMinTrackDuration(splits, TimeSpan.FromSeconds(60), TimeSpan.Zero));
    }

    [Fact]
    public void ApplyMinTrackDuration_DropsSplitsThatWouldMakeTooShortSegments()
    {
        // Arrange — 10 s split makes a 10 s first segment (< 12 s min) so it is dropped; 15 s and 40 s
        // both produce long-enough segments and are kept.
        var splits = new List<TimeSpan>
        {
            TimeSpan.FromSeconds(10),
            TimeSpan.FromSeconds(15),
            TimeSpan.FromSeconds(40)
        };

        // Act
        var result = SilenceAnalyzer.ApplyMinTrackDuration(
            splits, TimeSpan.FromSeconds(60), TimeSpan.FromSeconds(12));

        // Assert
        Assert.Equal([TimeSpan.FromSeconds(15), TimeSpan.FromSeconds(40)], result);
    }

    [Fact]
    public void ApplyMinTrackDuration_DropsTrailingSplitWhenTailTooShort()
    {
        // Arrange — a split at 20 s leaves only a 5 s tail (< 10 s min), so the split is dropped.
        var splits = new List<TimeSpan>
        {
            TimeSpan.FromSeconds(20)
        };

        // Act
        var result = SilenceAnalyzer.ApplyMinTrackDuration(
            splits, TimeSpan.FromSeconds(25), TimeSpan.FromSeconds(10));

        // Assert
        Assert.Empty(result);
    }
}
// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Audio.Pcm;
using Aurena.Core;

namespace Aurena.Tests.Services;

// Exercises the stateless F32LE sample math the PCM bridge runs on every crossfade callback:
// sample-aligning two co-playing streams (FitToBlock), summing them (MixF32Le), and scaling by the
// pre-EQ loudness gain (ApplyGain). Assertions read the audible result back as samples rather than
// inspecting byte layout, so they pin behaviour, not encoding mechanics.
public class PcmMixTests
{
    [Fact]
    public void MixF32Le_TwoStreamsAtUnityGain_SumsSamples()
    {
        // Arrange
        var primary = Pcm(0.1f, -0.05f);
        var fade = Pcm(0.2f, 0.025f);

        // Act
        var mixed = PcmMix.MixF32Le(primary, 1f, fade, 1f);

        // Assert
        Assert.Equal(new[]
        {
            0.3f,
            -0.025f
        }, Samples(mixed));
    }

    [Fact]
    public void MixF32Le_FactorsBelowUnity_ScalesEachStreamBeforeSumming()
    {
        // Arrange
        var primary = Pcm(0.1f);
        var fade = Pcm(0.2f);

        // Act
        var mixed = PcmMix.MixF32Le(primary, 0.5f, fade, 0.25f);

        // Assert
        Assert.Equal(new[]
        {
            0.1f
        }, Samples(mixed));
    }

    [Fact]
    public void MixF32Le_SumExceedsFullScale_KeepsTheOvershootForTheGainStageToResolve()
    {
        // Two streams that each sit near full scale sum past it mid-crossfade. The float bus deliberately
        // does NOT clamp here: the loudness gain applied immediately afterwards is usually below unity, so
        // clamping at the mix would flatten peaks that the finished block never actually reaches. The one
        // clamp lives at the end of ApplyGain, once the final level is known.
        var primary = Pcm(0.9f, -0.9f);
        var fade = Pcm(0.9f, -0.9f);

        // Act
        var mixed = PcmMix.MixF32Le(primary, 1f, fade, 1f);

        // Assert
        Assert.Equal(new[]
        {
            1.8f,
            -1.8f
        }, Samples(mixed));
    }

    [Fact]
    public void MixF32Le_ThenApplyGainBackToRange_RecoversThePeakUnclipped()
    {
        // The pairing the previous test exists for, and the regression the S16 mix could not avoid: a
        // crossfade summing past full scale, then normalised back down. Under the old integer path the mix
        // clamped first and the peak came back as a flattened 1.0 * 0.5; carrying the overshoot in float
        // means the sample survives at its true value.
        var mixed = PcmMix.MixF32Le(Pcm(0.9f), 1f, Pcm(0.9f), 1f);

        // Act
        PcmMix.ApplyGain(mixed, 0.5f);

        // Assert
        Assert.Equal(new[]
        {
            0.9f
        }, Samples(mixed));
    }

    [Fact]
    public void MixF32Le_StreamsOfUnequalLength_TreatsShorterAsSilencePastItsEnd()
    {
        // Arrange
        var primary = Pcm(0.1f, 0.2f, 0.3f);
        var fade = Pcm(0.05f);

        // Act
        var mixed = PcmMix.MixF32Le(primary, 1f, fade, 1f);

        // Assert
        Assert.Equal(new[]
        {
            0.15f,
            0.2f,
            0.3f
        }, Samples(mixed));
    }

    [Fact]
    public void ApplyGain_UnityGain_LeavesSamplesUntouched()
    {
        // Arrange
        var data = Pcm(0.1f, -0.2f, 0.3f);

        // Act
        PcmMix.ApplyGain(data, 1f);

        // Assert
        Assert.Equal(new[]
        {
            0.1f,
            -0.2f,
            0.3f
        }, Samples(data));
    }

    [Fact]
    public void ApplyGain_HalfGain_ScalesSamples()
    {
        // Arrange
        var data = Pcm(0.1f, -0.2f);

        // Act
        PcmMix.ApplyGain(data, 0.5f);

        // Assert
        Assert.Equal(new[]
        {
            0.05f,
            -0.1f
        }, Samples(data));
    }

    [Fact]
    public void ApplyGain_ZeroGain_SilencesEverySample()
    {
        // Arrange
        var data = Pcm(0.1f, -0.2f);

        // Act
        PcmMix.ApplyGain(data, 0f);

        // Assert
        Assert.Equal(new[]
        {
            0f,
            0f
        }, Samples(data));
    }

    [Fact]
    public void ApplyGain_AboveUnityGain_ClampsToFullScale()
    {
        // A loudness gain above 1 (a quiet track normalised up) can push a sample past full scale. This is
        // the single bounding point on the float bus: downstream elements expect normalised float, so the
        // block must leave here inside [-1, 1].
        var data = Pcm(0.6f, -0.6f);

        // Act
        PcmMix.ApplyGain(data, 2f);

        // Assert
        Assert.Equal(new[]
        {
            1f,
            -1f
        }, Samples(data));
    }

    [Fact]
    public void FitToBlock_HeadAlreadyFillsBlock_ReturnsBlockWithoutPullingFromProvider()
    {
        // Arrange
        var provider = new QueuedProvider(Pcm(99, 99));
        var leftover = Array.Empty<byte>();
        var ended = false;
        var head = Pcm(1, 2, 3, 4);

        // Act
        var block = PcmMix.FitToBlock(provider, head, ref ended, ref leftover, BytesFor(4));

        // Assert
        Assert.Equal(new float[]
        {
            1,
            2,
            3,
            4
        }, Samples(block));
        Assert.Empty(leftover);
        Assert.False(provider.WasPulled);
    }

    [Fact]
    public void FitToBlock_HeadShorterThanBlock_PullsFurtherChunksUpToBlockLength()
    {
        // Arrange
        var provider = new QueuedProvider(Pcm(3, 4), Pcm(5, 6));
        var leftover = Array.Empty<byte>();
        var ended = false;
        var head = Pcm(1, 2);

        // Act
        var block = PcmMix.FitToBlock(provider, head, ref ended, ref leftover, BytesFor(6));

        // Assert
        Assert.Equal(new float[]
        {
            1,
            2,
            3,
            4,
            5,
            6
        }, Samples(block));
        Assert.Empty(leftover);
    }

    [Fact]
    public void FitToBlock_ProviderOverfillsBlock_CarriesSurplusIntoLeftover()
    {
        // Arrange
        var provider = new QueuedProvider(Pcm(3, 4, 5, 6));
        var leftover = Array.Empty<byte>();
        var ended = false;
        var head = Pcm(1, 2);

        // Act
        var block = PcmMix.FitToBlock(provider, head, ref ended, ref leftover, BytesFor(4));

        // Assert
        Assert.Equal(new float[]
        {
            1,
            2,
            3,
            4
        }, Samples(block));
        Assert.Equal(new float[]
        {
            5,
            6
        }, Samples(leftover));
    }

    [Fact]
    public void FitToBlock_LeftoverFromLastCall_IsConsumedBeforeNewHead()
    {
        // Arrange
        var provider = new QueuedProvider();
        var leftover = Pcm(7, 8);
        var ended = false;
        var head = Pcm(1, 2);

        // Act
        var block = PcmMix.FitToBlock(provider, head, ref ended, ref leftover, BytesFor(4));

        // Assert
        Assert.Equal(new float[]
        {
            7,
            8,
            1,
            2
        }, Samples(block));
        Assert.Empty(leftover);
        Assert.False(provider.WasPulled);
    }

    [Fact]
    public void FitToBlock_ProviderEndsBeforeBlockIsFull_ReturnsShortBlockAndReportsEnded()
    {
        // Arrange
        var provider = new QueuedProvider(EndedChunk(Pcm(3, 4)));
        var leftover = Array.Empty<byte>();
        var ended = false;
        var head = Pcm(1, 2);

        // Act
        var block = PcmMix.FitToBlock(provider, head, ref ended, ref leftover, BytesFor(6));

        // Assert
        Assert.Equal(new float[]
        {
            1,
            2,
            3,
            4
        }, Samples(block));
        Assert.True(ended);
        Assert.Empty(leftover);
    }

    [Fact]
    public void FitToBlock_ProviderMomentarilyEmpty_ReturnsShortBlockWithoutEnding()
    {
        // Arrange
        var provider = new QueuedProvider(Array.Empty<byte>());
        var leftover = Array.Empty<byte>();
        var ended = false;
        var head = Pcm(1, 2);

        // Act
        var block = PcmMix.FitToBlock(provider, head, ref ended, ref leftover, BytesFor(6));

        // Assert
        Assert.Equal(new float[]
        {
            1,
            2
        }, Samples(block));
        Assert.False(ended);
        Assert.Empty(leftover);
    }

    private static byte[] Pcm(params float[] samples)
    {
        var bytes = new byte[samples.Length * sizeof(float)];
        Buffer.BlockCopy(samples, 0, bytes, 0, bytes.Length);
        return bytes;
    }

    private static float[] Samples(byte[] bytes)
    {
        var samples = new float[bytes.Length / sizeof(float)];
        Buffer.BlockCopy(bytes, 0, samples, 0, bytes.Length);
        return samples;
    }

    private static int BytesFor(int sampleCount)
        => sampleCount * sizeof(float);

    private static EndedBuffer EndedChunk(byte[] data)
        => new(data);

    private sealed record EndedBuffer(byte[] Data);

    // Hands out one queued chunk per FillBuffer call, reporting HasEnded only for chunks wrapped in
    // EndedBuffer. A plain byte[] is an ordinary mid-stream chunk; an empty one models a provider that
    // momentarily has nothing buffered. WasPulled records whether FitToBlock had to reach past `head`.
    private sealed class QueuedProvider : IPcmSampleProvider
    {
        private readonly Queue<(byte[] Data, bool HasEnded)> _chunks = new();

        public QueuedProvider(params object[] chunks)
        {
            foreach (var chunk in chunks)
            {
                _chunks.Enqueue(chunk switch
                {
                    EndedBuffer ended => (ended.Data, true),
                    byte[] data => (data, false),
                    _ => throw new ArgumentException($"Unsupported chunk type {chunk.GetType()}")
                });
            }
        }

        public bool WasPulled { get; private set; }

        public PcmFormat Format => PcmFormat.DefaultBus;

        public (byte[] Data, bool HasEnded) FillBuffer()
        {
            WasPulled = true;
            return _chunks.Count > 0 ? _chunks.Dequeue() : ([], false);
        }

        public bool TryGetPosition(out TimeSpan position, out TimeSpan duration)
        {
            position = TimeSpan.Zero;
            duration = TimeSpan.Zero;
            return false;
        }

        public void Seek(TimeSpan target)
        {
        }

        public event EventHandler? EndReached
        {
            add { }
            remove { }
        }
    }
}
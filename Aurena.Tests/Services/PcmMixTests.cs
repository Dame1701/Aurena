// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Aurena.Audio.Pcm;
using Aurena.Core;

namespace Aurena.Tests.Services;

// Exercises the stateless S16LE sample math the PCM bridge runs on every crossfade callback:
// sample-aligning two co-playing streams (FitToBlock), summing them (MixS16Le), and scaling by
// volume (ApplySoftwareVolume). Assertions read the audible result back as samples rather than
// inspecting byte layout, so they pin behaviour, not encoding mechanics.
public class PcmMixTests
{
    [Fact]
    public void MixS16Le_TwoStreamsAtUnityGain_SumsSamples()
    {
        // Arrange
        var primary = Pcm(1000, -500);
        var fade = Pcm(2000, 250);

        // Act
        var mixed = PcmMix.MixS16Le(primary, 1f, fade, 1f);

        // Assert
        Assert.Equal(new short[]
        {
            3000,
            -250
        }, Samples(mixed));
    }

    [Fact]
    public void MixS16Le_FactorsBelowUnity_ScalesEachStreamBeforeSumming()
    {
        // Arrange
        var primary = Pcm(1000);
        var fade = Pcm(2000);

        // Act
        var mixed = PcmMix.MixS16Le(primary, 0.5f, fade, 0.25f);

        // Assert
        Assert.Equal(new short[]
        {
            1000
        }, Samples(mixed));
    }

    [Fact]
    public void MixS16Le_SumExceedsRange_ClampsToS16Bounds()
    {
        // Arrange
        var primary = Pcm(30000, -30000);
        var fade = Pcm(30000, -30000);

        // Act
        var mixed = PcmMix.MixS16Le(primary, 1f, fade, 1f);

        // Assert
        Assert.Equal(new[]
        {
            short.MaxValue,
            short.MinValue
        }, Samples(mixed));
    }

    [Fact]
    public void MixS16Le_StreamsOfUnequalLength_TreatsShorterAsSilencePastItsEnd()
    {
        // Arrange
        var primary = Pcm(1000, 2000, 3000);
        var fade = Pcm(500);

        // Act
        var mixed = PcmMix.MixS16Le(primary, 1f, fade, 1f);

        // Assert
        Assert.Equal(new short[]
        {
            1500,
            2000,
            3000
        }, Samples(mixed));
    }

    [Fact]
    public void ApplySoftwareVolume_UnityVolume_LeavesSamplesUntouched()
    {
        // Arrange
        var data = Pcm(1000, -2000, 3000);

        // Act
        PcmMix.ApplySoftwareVolume(data, 1f, false);

        // Assert
        Assert.Equal(new short[]
        {
            1000,
            -2000,
            3000
        }, Samples(data));
    }

    [Fact]
    public void ApplySoftwareVolume_HalfVolume_ScalesSamples()
    {
        // Arrange
        var data = Pcm(1000, -2000);

        // Act
        PcmMix.ApplySoftwareVolume(data, 0.5f, false);

        // Assert
        Assert.Equal(new short[]
        {
            500,
            -1000
        }, Samples(data));
    }

    [Fact]
    public void ApplySoftwareVolume_Muted_SilencesEverySample()
    {
        // Arrange
        var data = Pcm(1000, -2000, 3000);

        // Act
        PcmMix.ApplySoftwareVolume(data, 0.8f, true);

        // Assert
        Assert.Equal(new short[]
        {
            0,
            0,
            0
        }, Samples(data));
    }

    [Fact]
    public void ApplySoftwareVolume_ZeroVolume_SilencesEverySample()
    {
        // Arrange
        var data = Pcm(1000, -2000);

        // Act
        PcmMix.ApplySoftwareVolume(data, 0f, false);

        // Assert
        Assert.Equal(new short[]
        {
            0,
            0
        }, Samples(data));
    }

    [Fact]
    public void ApplySoftwareVolume_AboveUnityGain_ClampsToS16Bounds()
    {
        // A boost (e.g. loudness gain > 1, folded into volume by the bridge) can push a sample past the
        // S16 range; it must clamp rather than wrap. Reachable in production via volume * loudnessGain.
        var data = Pcm(20000, -20000);

        // Act
        PcmMix.ApplySoftwareVolume(data, 2f, false);

        // Assert
        Assert.Equal(new[]
        {
            short.MaxValue,
            short.MinValue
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
        Assert.Equal(new short[]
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
        Assert.Equal(new short[]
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
        Assert.Equal(new short[]
        {
            1,
            2,
            3,
            4
        }, Samples(block));
        Assert.Equal(new short[]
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
        Assert.Equal(new short[]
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
        Assert.Equal(new short[]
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
        Assert.Equal(new short[]
        {
            1,
            2
        }, Samples(block));
        Assert.False(ended);
        Assert.Empty(leftover);
    }

    private static byte[] Pcm(params short[] samples)
    {
        var bytes = new byte[samples.Length * 2];
        for (var i = 0; i < samples.Length; i++)
        {
            bytes[i * 2] = (byte)(samples[i] & 0xFF);
            bytes[i * 2 + 1] = (byte)(samples[i] >> 8 & 0xFF);
        }

        return bytes;
    }

    private static short[] Samples(byte[] bytes)
    {
        var samples = new short[bytes.Length / 2];
        for (var i = 0; i < samples.Length; i++)
        {
            samples[i] = (short)(bytes[i * 2] | bytes[i * 2 + 1] << 8);
        }

        return samples;
    }

    private static int BytesFor(int sampleCount)
        => sampleCount * 2;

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
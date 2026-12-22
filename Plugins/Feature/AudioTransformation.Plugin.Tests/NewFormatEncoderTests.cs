// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using AudioTransformation.Plugin.Encoding;
using AudioTransformation.Plugin.Encoding.Formats.Aiff;
using AudioTransformation.Plugin.Encoding.Formats.Opus;
using AudioTransformation.Plugin.Encoding.Formats.WavPack;
using Aurena.Audio.GStreamer.Native;
using Microsoft.Extensions.Logging.Abstractions;
using TagLibFile = TagLib.File;
using Task = System.Threading.Tasks.Task;

namespace AudioTransformation.Plugin.Tests;

// The three encoding profiles added alongside TTA, each driven through the real pipeline
// (filesrc → decodebin → audioconvert → audioresample → <profile encoder> → filesink) on a generated WAV.
//
// Element availability is the whole risk here and it cannot be reasoned about: opusenc and oggmux are in
// -base, aiffmux is in -bad, wavpackenc is in the `wavpack` plugin, and a build whose GStreamer lacks any of
// them offers the user a profile that fails at encode time. So each asserts on the output's own magic bytes
// AND re-reads it through TagLib — a file whose header parses and whose duration and width come back right is
// a real file of that format, which a size check alone does not prove.
//
// ⚠ wavpackenc does NOT exist in Homebrew's GStreamer (no wavpack plugin, no libwavpack), so the WavPack case
// skips on a dev box and only really runs against the bundled framework. Same trap as WavPack decoding.
public sealed class NewFormatEncoderTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"aurena-newformats-{Guid.NewGuid():N}");

    public NewFormatEncoderTests()
    {
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, true);
        }
    }

    [GStreamerFact]
    public async Task Opus_EncodesToAnOggOpusFile()
    {
        // Arrange
        var descriptor = new OpusFormatDescriptor();
        if (!ElementsAvailable("opusenc", "oggmux"))
        {
            return;
        }

        // Act
        var destination = await EncodeAsync(descriptor, EncodingFormat.Opus, "tone.opus");

        // Assert
        var written = await File.ReadAllBytesAsync(destination);
        Assert.Equal("OggS"u8.ToArray(), written[..4]);
        Assert.Contains("OpusHead"u8.ToArray(), written[..128]);

        using var readBack = TagLibFile.Create(destination);
        Assert.Equal(TestData.Seconds, Math.Round(readBack.Properties.Duration.TotalSeconds));
    }

    [GStreamerFact]
    public async Task Aiff_EncodesToAnAiffFileAtTheChosenWidth()
    {
        // Arrange
        var descriptor = new AiffFormatDescriptor();
        if (!ElementsAvailable("aiffmux"))
        {
            return;
        }

        var twentyFourBit = descriptor.SerializeViewModel(new AiffSettingsViewModel { BitsPerSample = 24 });

        // Act
        var destination = await EncodeAsync(descriptor, EncodingFormat.Aiff, "tone.aiff", twentyFourBit);

        // Assert
        var written = await File.ReadAllBytesAsync(destination);
        Assert.Equal("FORM"u8.ToArray(), written[..4]);
        Assert.Equal("AIFF"u8.ToArray(), written[8..12]);

        // The capsfilter is the only thing asking for 24-bit, and big-endian is the only spelling aiffmux
        // accepts — so this is what proves both, rather than that a file merely appeared.
        using var readBack = TagLibFile.Create(destination);
        Assert.Equal(24, readBack.Properties.BitsPerSample);
        Assert.Equal(TestData.Seconds, Math.Round(readBack.Properties.Duration.TotalSeconds));
    }

    [GStreamerFact]
    public async Task WavPack_EncodesToALosslessWavPackFile()
    {
        // Arrange
        var descriptor = new WavPackFormatDescriptor();
        if (!ElementsAvailable("wavpackenc"))
        {
            return;
        }

        var highCompression = descriptor.SerializeViewModel(new WavPackSettingsViewModel
        {
            Mode = WavPackCompressionMode.High,
            ExtraProcessing = 2
        });

        // Act
        var destination = await EncodeAsync(descriptor, EncodingFormat.WavPack, "tone.wv", highCompression);

        // Assert
        var written = await File.ReadAllBytesAsync(destination);
        Assert.Equal("wvpk"u8.ToArray(), written[..4]);

        using var readBack = TagLibFile.Create(destination);
        Assert.Equal(TestData.Seconds, Math.Round(readBack.Properties.Duration.TotalSeconds));

        // The tone is 16-bit. Newer wavpackenc keeps it at 16; the 1.20 floor (measured on ubuntu-22.04) stores
        // the same samples at 32. Either is lossless, and the width is the element's negotiation to make.
        Assert.Contains(readBack.Properties.BitsPerSample, new[] { 16, 32 });
    }

    // A lossless profile has no bitrate to reduce, so a streaming client's maxBitRate must leave it alone —
    // the alternative would be silently re-encoding a lossless target at a lossy rate.
    [GStreamerFact]
    public void A_lossless_profile_ignores_a_streaming_bitrate_cap()
    {
        // Arrange
        // Through the interface: ClampStreamingBitrate is a default interface member, and a lossless format
        // leaving it unimplemented is exactly the behaviour under test.
        IEncodingFormatDescriptor aiff = new AiffFormatDescriptor();
        IEncodingFormatDescriptor wavpack = new WavPackFormatDescriptor();

        // Act
        var clampedAiff = aiff.ClampStreamingBitrate(aiff.CreateDefaultData(), 96);
        var clampedWavPack = wavpack.ClampStreamingBitrate(wavpack.CreateDefaultData(), 96);

        // Assert
        Assert.Equal(aiff.CreateDefaultData(), clampedAiff);
        Assert.Equal(wavpack.CreateDefaultData(), clampedWavPack);
    }

    // Opus is the one new format with a rate to cap, and unlike Vorbis every one of its modes has a bitrate
    // number — so the clamp always applies rather than only in a "bitrate mode".
    [GStreamerFact]
    public void Opus_clamps_its_bitrate_to_a_streaming_cap()
    {
        // Arrange
        var descriptor = new OpusFormatDescriptor();
        var vm = new OpusSettingsViewModel { Bitrate = 256, BitrateMode = OpusBitrateMode.Vbr };
        var data = descriptor.SerializeViewModel(vm);

        // Act
        var clamped = descriptor.ClampStreamingBitrate(data, 96);

        // Assert
        var readBack = new OpusSettingsViewModel();
        descriptor.PopulateViewModel(readBack, clamped);
        Assert.Equal(96, readBack.Bitrate);
        Assert.Equal(OpusBitrateMode.Vbr, readBack.BitrateMode);
    }

    private async Task<string> EncodeAsync(
        IEncodingFormatDescriptor descriptor, EncodingFormat format, string outputName, string? data = null)
    {
        var source = Path.Combine(_root, "tone.wav");
        WriteSineWav(source, TestData.Seconds);
        var destination = Path.Combine(_root, outputName);

        var encoder = new GStreamerAudioEncoder(TestGStreamer.Runtime, [descriptor], NullLogger<GStreamerAudioEncoder>.Instance);
        var profile = new EncodingProfileItem
        {
            Id = Guid.NewGuid(),
            Name = descriptor.DisplayName,
            Format = format,
            Data = data ?? descriptor.CreateDefaultData()
        };

        await encoder.EncodeAsync(source, destination, profile, null, CancellationToken.None);

        Assert.True(File.Exists(destination), "the encoder produced no output file");
        return destination;
    }

    // Skip rather than fail where the runtime lacks the plugin: a dev box without the bundled framework has no
    // wavpackenc at all, and a test that fails there would be noise rather than a finding.
    private static bool ElementsAvailable(params string[] factories)
    {

        foreach (var factory in factories)
        {
            if (!GstElement.IsAvailable(factory))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Writes a 44.1 kHz 16-bit stereo sine-tone WAV — real decodable audio, no test asset needed.</summary>
    private static void WriteSineWav(string path, int seconds)
    {
        const int sampleRate = 44100;
        const short channels = 2;
        const short bitsPerSample = 16;
        var frames = sampleRate * seconds;
        var dataBytes = frames * channels * (bitsPerSample / 8);

        using var stream = new FileStream(path, FileMode.Create, FileAccess.Write);
        using var writer = new BinaryWriter(stream);

        writer.Write("RIFF"u8);
        writer.Write(36 + dataBytes);
        writer.Write("WAVE"u8);
        writer.Write("fmt "u8);
        writer.Write(16);
        writer.Write((short)1);
        writer.Write(channels);
        writer.Write(sampleRate);
        writer.Write(sampleRate * channels * (bitsPerSample / 8));
        writer.Write((short)(channels * (bitsPerSample / 8)));
        writer.Write(bitsPerSample);
        writer.Write("data"u8);
        writer.Write(dataBytes);

        for (var frame = 0; frame < frames; frame++)
        {
            var sample = (short)(Math.Sin(2 * Math.PI * 440 * frame / sampleRate) * short.MaxValue * 0.5);
            writer.Write(sample);
            writer.Write(sample);
        }
    }

    private static class TestData
    {
        public const int Seconds = 2;
    }
}

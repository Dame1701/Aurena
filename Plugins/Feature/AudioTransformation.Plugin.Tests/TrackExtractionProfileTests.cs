// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using AudioTransformation.Plugin.Encoding;
using AudioTransformation.Plugin.Encoding.Formats.Opus;
using AudioTransformation.Plugin.TrackSplitter;
using Gst;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Task = System.Threading.Tasks.Task;

namespace AudioTransformation.Plugin.Tests;

// The Track Splitter used to name its own encoder elements, knowing only flacenc and lamemp3enc and falling
// back to flacenc for everything else — so splitting with an Ogg or AAC profile silently wrote FLAC, and
// Opus, AIFF and WavPack would have gone the same way. It now cuts to a temporary WAV and hands that to the
// shared IAudioEncoder, so the profile decides both the extension and the encoder.
//
// A real pipeline, because that silent substitution is invisible to a substituted encoder: the assertion that
// matters is the bytes on disk being the format the profile asked for.
public sealed class TrackExtractionProfileTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"aurena-split-{Guid.NewGuid():N}");

    public TrackExtractionProfileTests()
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
    public async Task A_split_is_written_in_the_profiles_own_format()
    {
        // Arrange
        Application.Init();
        if (ElementFactory.Make("opusenc", null) is null)
        {
            return;
        }

        var descriptor = new OpusFormatDescriptor();
        var profile = new EncodingProfileItem
        {
            Id = Guid.NewGuid(),
            Name = "Opus",
            Format = EncodingFormat.Opus,
            Data = descriptor.CreateDefaultData()
        };

        var profiles = Substitute.For<IEncodingProfileService>();
        profiles.FileExtensionFor(profile).Returns(descriptor.FileExtension);

        var service = new TrackExtractionService(
            TestGStreamer.Runtime,
            new GStreamerAudioEncoder(TestGStreamer.Runtime, [descriptor], NullLogger<GStreamerAudioEncoder>.Instance),
            profiles, NullLogger<TrackExtractionService>.Instance);

        var source = Path.Combine(_root, "album.wav");
        WriteSineWav(source, TestData.SourceSeconds);

        // Act
        var written = await service.ExtractTracksAsync(source, _root,
            [new TrackExtractionService.SegmentInfo(TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(3), "Track One")],
            profile, null, CancellationToken.None);

        // Assert
        var output = Assert.Single(written);
        Assert.Equal(".opus", Path.GetExtension(output));

        var bytes = await File.ReadAllBytesAsync(output);
        Assert.Equal("OggS"u8.ToArray(), bytes[..4]);
        Assert.Contains("OpusHead"u8.ToArray(), bytes[..128]);
    }

    // The segment bounds still have to survive the extra WAV stage — a two-stage encode that lost the seek
    // would quietly write the whole source under each track's name.
    [GStreamerFact]
    public async Task A_split_covers_only_its_own_segment()
    {
        // Arrange
        Application.Init();
        if (ElementFactory.Make("opusenc", null) is null)
        {
            return;
        }

        var descriptor = new OpusFormatDescriptor();
        var profile = new EncodingProfileItem
        {
            Id = Guid.NewGuid(),
            Name = "Opus",
            Format = EncodingFormat.Opus,
            Data = descriptor.CreateDefaultData()
        };

        var profiles = Substitute.For<IEncodingProfileService>();
        profiles.FileExtensionFor(profile).Returns(descriptor.FileExtension);

        var service = new TrackExtractionService(
            TestGStreamer.Runtime,
            new GStreamerAudioEncoder(TestGStreamer.Runtime, [descriptor], NullLogger<GStreamerAudioEncoder>.Instance),
            profiles, NullLogger<TrackExtractionService>.Instance);

        var source = Path.Combine(_root, "album.wav");
        WriteSineWav(source, TestData.SourceSeconds);

        // Act
        var written = await service.ExtractTracksAsync(source, _root,
            [new TrackExtractionService.SegmentInfo(TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(3), "Track One")],
            profile, null, CancellationToken.None);

        // Assert
        var output = Assert.Single(written);
        using var readBack = TagLib.File.Create(output);
        Assert.Equal(TestData.SegmentSeconds, Math.Round(readBack.Properties.Duration.TotalSeconds));
    }

    /// <summary>Writes a 44.1 kHz 16-bit stereo sine-tone WAV — real decodable audio, no test asset needed.</summary>
    internal static void WriteSineWav(string path, int seconds)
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
        public const int SourceSeconds = 6;
        public const int SegmentSeconds = 2;
    }
}

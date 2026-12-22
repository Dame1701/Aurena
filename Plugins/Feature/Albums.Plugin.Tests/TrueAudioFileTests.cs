// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Metadata.TrueAudio;
using TagLib;
using TagLibFile = TagLib.File;

namespace Albums.Plugin.Tests;

// TagLibSharp 2.3 ships no TTA reader, so without the one this plugin registers, TagLib.File.Create throws
// UnsupportedFormatException and a .tta can never be scanned — never imported, and so never played, however
// well GStreamer decodes it. These pin the whole of what the library derives from a .tta.
//
// The fixture's header is real and its frames are filler, which is all that matters here: TagLib reads the
// 22-byte header and the tags at each end and never looks at a frame. Real-file decoding is verified by hand
// against ffmpeg-produced TTA files, as it is for APE, Musepack and WavPack.
public sealed class TrueAudioFileTests : IDisposable
{
    private readonly string directory =
        Path.Combine(Path.GetTempPath(), $"aurena-tta-{Guid.NewGuid():N}");

    public TrueAudioFileTests()
    {
        Directory.CreateDirectory(directory);
        TrueAudioTagSupport.Ensure();
    }

    public void Dispose()
    {
        if (Directory.Exists(directory))
        {
            Directory.Delete(directory, true);
        }
    }

    [Fact]
    public void A_tta_file_opens_through_taglib()
    {
        // Arrange
        var path = Path.Combine(directory, "opens.tta");
        TtaFixture.Write(path);

        // Act
        using var file = TagLibFile.Create(path);

        // Assert
        Assert.NotNull(file.Properties);
    }

    [Fact]
    public void The_duration_is_exact_because_tta_stores_its_sample_count()
    {
        // Arrange
        var path = Path.Combine(directory, "duration.tta");
        TtaFixture.Write(path, sampleRate: TestData.SampleRate, duration: TestData.Duration);

        // Act
        using var file = TagLibFile.Create(path);

        // Assert
        Assert.Equal(TestData.Duration, file.Properties.Duration);
    }

    [Theory]
    [InlineData(8)]
    [InlineData(16)]
    [InlineData(24)]
    public void The_sample_width_is_read_from_the_header(int bitsPerSample)
    {
        // Arrange
        var path = Path.Combine(directory, $"width-{bitsPerSample}.tta");
        TtaFixture.Write(path, bitsPerSample: bitsPerSample);

        // Act
        using var file = TagLibFile.Create(path);

        // Assert
        Assert.Equal(bitsPerSample, file.Properties.BitsPerSample);
    }

    [Fact]
    public void The_rate_and_channel_count_are_read_from_the_header()
    {
        // Arrange
        var path = Path.Combine(directory, "shape.tta");
        TtaFixture.Write(path, channels: 1, sampleRate: 48000);

        // Act
        using var file = TagLibFile.Create(path);

        // Assert
        Assert.Equal(48000, file.Properties.AudioSampleRate);
        Assert.Equal(1, file.Properties.AudioChannels);
    }

    [Fact]
    public void Tags_written_to_a_tta_read_back()
    {
        // Arrange
        var path = Path.Combine(directory, "tagged.tta");
        TtaFixture.Write(path, TestData.Title, TestData.Album, TestData.Artist, TestData.TrackNumber);

        // Act
        using var file = TagLibFile.Create(path);

        // Assert
        Assert.Equal(TestData.Title, file.Tag.Title);
        Assert.Equal(TestData.Album, file.Tag.Album);
        Assert.Equal(TestData.Artist, file.Tag.FirstPerformer);
        Assert.Equal(TestData.TrackNumber, file.Tag.Track);
    }

    // The reader creates an APEv2 tag on a file that arrives with none, so a write has somewhere to land —
    // the same choice TagLib's own WavPack reader makes, and what ffmpeg-produced TTA files already carry.
    [Fact]
    public void An_untagged_tta_still_offers_a_tag_to_write_into()
    {
        // Arrange
        var path = Path.Combine(directory, "untagged.tta");
        TtaFixture.Write(path);

        // Act
        using var file = TagLibFile.Create(path);

        // Assert
        Assert.Equal(TagTypes.None, file.TagTypesOnDisk);
        Assert.Equal(TagTypes.Ape, file.TagTypes);
    }

    // The reference TTA encoder puts ID3v2 at the front, where NonContainer finds it before the audio starts —
    // so the header has to be located past it, not at byte zero.
    [Fact]
    public void An_id3v2_tag_at_the_front_does_not_hide_the_stream_header()
    {
        // Arrange
        var path = Path.Combine(directory, "id3-at-front.tta");
        TtaFixture.Write(path, sampleRate: TestData.SampleRate, duration: TestData.Duration);

        using (var toTag = TagLibFile.Create(path))
        {
            toTag.RemoveTags(TagTypes.Ape);
            var id3 = toTag.GetTag(TagTypes.Id3v2, true);
            Assert.NotNull(id3);
            id3.Title = TestData.Title;
            toTag.Save();
        }

        // Act
        using var file = TagLibFile.Create(path);

        // Assert
        Assert.Equal(TestData.Title, file.Tag.Title);
        Assert.Equal(TestData.Duration, file.Properties.Duration);
    }

    // A file that only claims to be TTA costs one file, not the album — the same shape of failure an AIFF-C
    // already produces, which the scan tests pin.
    [Fact]
    public void A_file_that_is_not_tta_is_rejected_as_corrupt()
    {
        // Arrange
        var path = Path.Combine(directory, "not-really.tta");
        TtaFixture.WriteNotTta(path);

        // Act
        var opening = () => TagLibFile.Create(path);

        // Assert
        Assert.Throws<CorruptFileException>(opening);
    }

    [Fact]
    public void Registering_the_reader_twice_is_harmless()
    {
        // Arrange
        TrueAudioTagSupport.Ensure();

        // Act
        var registeringAgain = TrueAudioTagSupport.Ensure;

        // Assert
        registeringAgain();
    }

    private static class TestData
    {
        public const string Title = "Sweep";
        public const string Album = "True Audio Probe";
        public const string Artist = "Test Artist";
        public const uint TrackNumber = 7;
        public const int SampleRate = 44100;

        public static readonly TimeSpan Duration = TimeSpan.FromSeconds(3);
    }
}

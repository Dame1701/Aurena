// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using AudioTransformation.Plugin.Encoding;
using Avalonia.Threading;
using Microsoft.Extensions.Logging.Abstractions;

namespace AudioTransformation.Plugin.TrackSplitter;

/// <summary>Design-time only — provides dummy tracks for the Avalonia previewer.</summary>
internal class TrackSplitterViewModelDesign : TrackSplitterViewModel
{
    public TrackSplitterViewModelDesign()
        : base(new SilenceDetectionService(),
            new TrackExtractionService(new NullAudioEncoder(), new NullEncodingProfileService()),
            new TrackPreviewService(NullLogger<TrackPreviewService>.Instance),
            new NullEncodingProfileService(), Dispatcher.UIThread)
    {
        Segments.VisibleTrackSegments =
        [
            MakeSegment(1, "Dark Side Of The Moon 01", "00:00:00.0", "00:03:52.0"),
            MakeSegment(2, "Dark Side Of The Moon 02", "00:03:52.0", "00:07:05.0"),
            MakeSegment(3, "Dark Side Of The Moon 03", "00:07:05.0", "00:10:48.0"),
            MakeSegment(4, "Dark Side Of The Moon 04", "00:10:48.0", "00:13:32.0"),
            MakeSegment(5, "Dark Side Of The Moon 05", "00:13:32.0", "00:17:04.0"),
            MakeSegment(6, "Dark Side Of The Moon 06", "00:17:04.0", "00:20:44.0"),
            MakeSegment(7, "Dark Side Of The Moon 07", "00:20:44.0", "00:24:35.0"),
            MakeSegment(10, "Dark Side Of The Moon 08", "00:24:35.0", "00:27:58.0"),
            MakeSegment(100, "Dark Side Of The Moon 09", "00:27:58.0", "00:31:44.0")
        ];
    }

    private static TrackSegmentViewModel MakeSegment(int number, string name, string start, string end)
        => new()
        {
            TrackNumber = number,
            TrackName = name,
            Start = TimeSpan.Parse(start),
            End = TimeSpan.Parse(end)
        };

    // Design-time only: the previewer never runs an extraction, so nothing here is reachable with a real
    // profile. Mirrors NullEncodingProfileService below.
    private sealed class NullAudioEncoder : IAudioEncoder
    {
        public Task EncodeAsync(
            string inputPath, string outputPath, EncodingProfileItem profile, IProgress<double>? progress,
            CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task EncodeToStreamAsync(
            string inputPath, Stream output, EncodingProfileItem profile, int maxBitRateKbps,
            CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task EncodePcmToStreamAsync(
            Stream pcm, int sampleRate, int channels, Stream output, EncodingProfileItem profile,
            int maxBitRateKbps, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }

    private sealed class NullEncodingProfileService : IEncodingProfileService
    {
        public Task<List<EncodingProfileItem>> GetAllAsync()
            => Task.FromResult(new List<EncodingProfileItem>());

        // Design-time only, and GetAllAsync offers no profiles, so nothing can reach this with a real one.
        public string FileExtensionFor(EncodingProfileItem profile)
            => throw new NotSupportedException();

        public string StreamingFileExtensionFor(EncodingProfileItem profile)
            => throw new NotSupportedException();

        public Task<EncodingProfileItem> AddAsync(string name, EncodingFormat format, string data)
            => throw new NotSupportedException();

        public Task UpdateAsync(EncodingProfileItem item)
            => Task.CompletedTask;

        public Task DeleteAsync(Guid id)
            => Task.CompletedTask;
    }
}
// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using AudioTransformation.Plugin.Design;
using AudioTransformation.Plugin.Encoding;
using Avalonia.Threading;

namespace AudioTransformation.Plugin.TrackSplitter;

/// <summary>Design-time only — provides dummy tracks for the Avalonia previewer.</summary>
internal class TrackSplitterViewModelDesign : TrackSplitterViewModel
{
    public TrackSplitterViewModelDesign()
        : base(
            // The previewer never analyses or extracts, so neither step is reachable here.
            (_, _, _, _, _, _, _) => throw new NotSupportedException(),
            (_, _, _, _, _, _) => throw new NotSupportedException(),
            new SilentSegmentPreview(),
            new NullEncodingProfileService(), Dispatcher.UIThread, new NullMessageBus())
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

    private sealed class SilentSegmentPreview : ISegmentPreview
    {
        public void PlaySegment(
            string filePath, TimeSpan start, TimeSpan end, Action<TimeSpan> onPosition, Action onStopped)
            => onStopped();

        public void SeekTo(TimeSpan position, TimeSpan segmentEnd)
        {
        }

        public void Stop()
        {
        }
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

        public string StreamingContentTypeFor(EncodingProfileItem profile)
            => throw new NotSupportedException();

        public Task<EncodingProfileItem?> FindAsync(Guid id)
            => Task.FromResult<EncodingProfileItem?>(null);

        public Task<EncodingProfileItem> AddAsync(string name, EncodingFormat format, string data)
            => throw new NotSupportedException();

        public Task UpdateAsync(EncodingProfileItem item)
            => Task.CompletedTask;

        public Task DeleteAsync(Guid id)
            => Task.CompletedTask;
    }
}
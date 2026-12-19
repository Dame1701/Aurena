// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
namespace AudioTransformation.Plugin.TrackSplitter;

/// <summary>Plays one stretch of a file so the user can hear where a split falls.</summary>
internal interface ISegmentPreview
{
    void PlaySegment(string filePath, TimeSpan start, TimeSpan end, Action<TimeSpan> onPosition, Action onStopped);

    void SeekTo(TimeSpan position, TimeSpan segmentEnd);

    void Stop();
}

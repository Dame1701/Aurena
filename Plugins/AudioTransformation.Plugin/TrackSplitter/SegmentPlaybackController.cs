// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Windows.Input;
using AudioTransformation.Plugin.TrackSplitter.Services;
using Avalonia.Threading;
using ReactiveUI;

namespace AudioTransformation.Plugin.TrackSplitter;

/// <summary>
///     Owns the segment-preview transport: which track is playing, the pending-seek cursor used
///     to resume a paused segment, and the live <see cref="PlaybackPosition" />.  Drives
///     <see cref="TrackPreviewService" /> and stamps <see cref="TrackSegmentViewModel.IsPlaying" /> /
///     <see cref="TrackSegmentViewModel.IsPaused" /> onto the segment rows it is given.
/// </summary>
internal sealed class SegmentPlaybackController : ReactiveObject
{
    private const int NoTrackPlaying = -1;
    private readonly IDispatcher _dispatcher;
    private readonly TrackPreviewService _previewService;

    private string _filePath = string.Empty;
    private TimeSpan? _pendingSeekOffset; // position to start from on next play (nothing-playing case)
    private int _pendingSeekTrackNumber = NoTrackPlaying;
    private int _playingTrackNumber = NoTrackPlaying;
    private IReadOnlyList<TrackSegmentViewModel> _segments = [];

    public SegmentPlaybackController(TrackPreviewService previewService, IDispatcher dispatcher)
    {
        _previewService = previewService;
        _dispatcher = dispatcher;

        StopCommand = ReactiveCommand.Create(
            Stop,
            this.WhenAnyValue(x => x.PlaybackPosition, p => p.HasValue));
    }

    /// <summary>
    ///     Current playback position, or <c>null</c> when nothing is playing.
    ///     Bound to <see cref="Controls.TrackTimelineControl.PlaybackPosition" />.
    /// </summary>
    public TimeSpan? PlaybackPosition
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    /// <summary>Shared across all rows — stops playback and resets the position cursor.</summary>
    public ICommand StopCommand { get; }

    /// <summary>The file segments are previewed from. Set when a new file is loaded.</summary>
    public void SetSource(string filePath)
    {
        _filePath = filePath;
    }

    /// <summary>
    ///     Points the controller at the current segment set (after a rebuild) so seek/flag
    ///     operations resolve against the live rows.
    /// </summary>
    public void SetSegments(IReadOnlyList<TrackSegmentViewModel> segments)
    {
        _segments = segments;
    }

    /// <summary>
    ///     Handles a click on the waveform at <paramref name="clickedTime" />: resumes/seeks the
    ///     playing segment, switches segments, or arms a pending seek if nothing is playing.
    ///     Callers gate this on the review state.
    /// </summary>
    public void Seek(TimeSpan clickedTime)
    {
        var segment = _segments.FirstOrDefault(s => clickedTime >= s.Start && clickedTime < s.End)
                      ?? _segments.LastOrDefault();
        if (segment is null)
        {
            return;
        }

        var clickedSegmentIsPlaying = _playingTrackNumber == segment.TrackNumber;
        var anotherSegmentIsPlaying = _playingTrackNumber != NoTrackPlaying;

        if (clickedSegmentIsPlaying)
        {
            PlaybackPosition = clickedTime;
            _previewService.SeekTo(clickedTime, segment.End);
        }
        else if (anotherSegmentIsPlaying)
        {
            PlaySegmentFrom(segment, clickedTime);
        }
        else
        {
            // Pressing play later starts from here rather than the segment start.
            PlaybackPosition = clickedTime;
            _pendingSeekOffset = clickedTime;
            _pendingSeekTrackNumber = segment.TrackNumber;
        }
    }

    public void TogglePlay(TrackSegmentViewModel segment)
    {
        var clickedSegmentIsPlaying = _playingTrackNumber == segment.TrackNumber;
        if (clickedSegmentIsPlaying)
        {
            Pause();
            return;
        }

        var hasPendingSeekForSegment = _pendingSeekTrackNumber == segment.TrackNumber && _pendingSeekOffset.HasValue;
        var startFrom = hasPendingSeekForSegment
            ? _pendingSeekOffset.Value
            : segment.Start;

        PlaySegmentFrom(segment, startFrom);
    }

    public void Stop()
    {
        _previewService.Stop();
        _playingTrackNumber = NoTrackPlaying;
        PlaybackPosition = null;
        ClearPendingSeek();
        RefreshFlags();
    }

    /// <summary>Re-stamps play/pause flags onto the current segment rows.</summary>
    public void RefreshFlags()
    {
        var playingTrackNumber = _playingTrackNumber;
        var pausedTrackNumber = _pendingSeekTrackNumber;
        var hasPendingSeek = _pendingSeekOffset.HasValue;

        foreach (var seg in _segments)
        {
            seg.IsPlaying = seg.TrackNumber == playingTrackNumber;
            seg.IsPaused = !seg.IsPlaying && seg.TrackNumber == pausedTrackNumber && hasPendingSeek;
        }
    }

    private void PlaySegmentFrom(TrackSegmentViewModel segment, TimeSpan startFrom)
    {
        ClearPendingSeek();
        _playingTrackNumber = segment.TrackNumber;
        PlaybackPosition = startFrom;
        RefreshFlags();

        _previewService.PlaySegment(
            _filePath, startFrom, segment.End,
            pos => _dispatcher.Post(() =>
            {
                if (_playingTrackNumber == segment.TrackNumber)
                {
                    PlaybackPosition = pos;
                }
            }, DispatcherPriority.Background),
            () => _dispatcher.Post(() =>
            {
                if (_playingTrackNumber == segment.TrackNumber)
                {
                    Stop();
                }
            }));
    }

    private void Pause()
    {
        var pausedAt = PlaybackPosition;
        _previewService.Stop();
        // Keep PlaybackPosition where it is — don't reset it
        if (pausedAt.HasValue)
        {
            _pendingSeekOffset = pausedAt;
            _pendingSeekTrackNumber = _playingTrackNumber;
        }

        _playingTrackNumber = NoTrackPlaying;
        RefreshFlags();
    }

    private void ClearPendingSeek()
    {
        _pendingSeekOffset = null;
        _pendingSeekTrackNumber = NoTrackPlaying;
    }
}

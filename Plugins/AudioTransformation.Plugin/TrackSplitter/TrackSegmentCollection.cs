// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.ObjectModel;
using System.Collections.Specialized;
using ReactiveUI;

namespace AudioTransformation.Plugin.TrackSplitter;

/// <summary>
///     The segment/region model: turns the user's split points (plus the file duration) into the
///     ordered <see cref="TrackSegmentViewModel" /> rows that will be extracted, filters them to the
///     timeline's view range, and tracks the two-way selection shared with
///     <see cref="Controls.TrackTimelineControl" />.
/// </summary>
internal sealed class TrackSegmentCollection : ReactiveObject
{
    private readonly IObservable<bool> _canPlay;
    private readonly SegmentPlaybackController _playback;
    private List<TrackSegmentViewModel> _allSegments = [];
    private TimeSpan _duration;
    private string _filePath = string.Empty;
    private TrackSegmentViewModel? _selectedSegment;
    private int _selectedSplitHandleIndex = -1;
    private bool _syncingSelection;
    private TimeSpan _viewEnd;
    private TimeSpan _viewStart;
    private List<TrackSegmentViewModel> _visibleTrackSegments = [];

    public TrackSegmentCollection(SegmentPlaybackController playback, IObservable<bool> canPlay)
    {
        _playback = playback;
        _canPlay = canPlay;

        SplitPoints = [];
        SplitPoints.CollectionChanged += OnSplitPointsChanged;
    }

    /// <summary>The source file — its name seeds default track names. Set when a file is loaded.</summary>
    public string FilePath
    {
        get => _filePath;
        set => _filePath = value;
    }

    /// <summary>Total file duration. Changing it rebuilds every segment.</summary>
    public TimeSpan Duration
    {
        get => _duration;
        set
        {
            this.RaiseAndSetIfChanged(ref _duration, value);
            Rebuild();
        }
    }

    /// <summary>The split points the segments are derived from; mutated in place by the timeline.</summary>
    public ObservableCollection<TimeSpan> SplitPoints { get; }

    /// <summary>Every segment, regardless of the current view range. Source for extraction.</summary>
    public IReadOnlyList<TrackSegmentViewModel> AllSegments => _allSegments;

    // ─── View range (pushed from TrackTimelineControl via OneWayToSource) ─────

    public TimeSpan ViewStart
    {
        get => _viewStart;
        set => this.RaiseAndSetIfChanged(ref _viewStart, value);
    }

    public TimeSpan ViewEnd
    {
        get => _viewEnd;
        set
        {
            this.RaiseAndSetIfChanged(ref _viewEnd, value);
            RefreshVisibleSegments();
        }
    }

    public List<TrackSegmentViewModel> VisibleTrackSegments
    {
        get => _visibleTrackSegments;
        internal set => this.RaiseAndSetIfChanged(ref _visibleTrackSegments, value);
    }

    public TimeSpan HighlightStart => _selectedSegment?.Start ?? TimeSpan.Zero;
    public TimeSpan HighlightEnd => _selectedSegment?.End ?? TimeSpan.Zero;

    /// <summary>Bound two-way to <c>TrackTimelineControl.SelectedSplitIndex</c>.</summary>
    public int SelectedSplitHandleIndex
    {
        get => _selectedSplitHandleIndex;
        set
        {
            this.RaiseAndSetIfChanged(ref _selectedSplitHandleIndex, value);
            if (_syncingSelection)
            {
                return;
            }

            _syncingSelection = true;
            try
            {
                var trackNumber = RawHandleIndexToSortedTrackNumber(value);
                _selectedSegment = _visibleTrackSegments.FirstOrDefault(s => s.TrackNumber == trackNumber);
                this.RaisePropertyChanged(nameof(SelectedSegment));
                this.RaisePropertyChanged(nameof(HighlightStart));
                this.RaisePropertyChanged(nameof(HighlightEnd));
            }
            finally
            {
                _syncingSelection = false;
            }
        }
    }

    /// <summary>Bound two-way to <c>ListBox.SelectedItem</c>.</summary>
    public TrackSegmentViewModel? SelectedSegment
    {
        get => _selectedSegment;
        set
        {
            // Guard first — during a refresh the ListBox nulls SelectedItem when ItemsSource
            // changes; we don't want that to overwrite the selection we are about to restore.
            if (_syncingSelection)
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref _selectedSegment, value);
            this.RaisePropertyChanged(nameof(HighlightStart));
            this.RaisePropertyChanged(nameof(HighlightEnd));
            _syncingSelection = true;
            try
            {
                _selectedSplitHandleIndex = SortedTrackNumberToRawHandleIndex(value?.TrackNumber ?? -1);
                this.RaisePropertyChanged(nameof(SelectedSplitHandleIndex));
            }
            finally
            {
                _syncingSelection = false;
            }
        }
    }

    /// <summary>Resets the model to its empty state when a file is cleared or reloaded.</summary>
    public void Clear()
    {
        Duration = TimeSpan.Zero; // empties segments (disposing their commands) and notifies the timeline
        SplitPoints.Clear();
    }

    /// <summary>Selects the segment occupying the slot clicked at <paramref name="clickedTime" />.</summary>
    public void SelectRegionAt(TimeSpan clickedTime)
    {
        if (_duration <= TimeSpan.Zero)
        {
            return;
        }

        var trackNumber = TrackSlotAt(clickedTime);

        _syncingSelection = true;
        try
        {
            _selectedSegment = _visibleTrackSegments.FirstOrDefault(s => s.TrackNumber == trackNumber);
            _selectedSplitHandleIndex = SortedTrackNumberToRawHandleIndex(trackNumber);
            this.RaisePropertyChanged(nameof(SelectedSegment));
            this.RaisePropertyChanged(nameof(SelectedSplitHandleIndex));
            this.RaisePropertyChanged(nameof(HighlightStart));
            this.RaisePropertyChanged(nameof(HighlightEnd));
        }
        finally
        {
            _syncingSelection = false;
        }
    }

    private int TrackSlotAt(TimeSpan clickedTime)
    {
        var ordered = SplitPoints.OrderBy(t => t).ToList();
        var boundaries = new List<TimeSpan>(ordered.Count + 2) { TimeSpan.Zero };
        boundaries.AddRange(ordered);
        boundaries.Add(_duration);

        var boundariesAtOrBeforeClick = boundaries.TakeWhile(b => b <= clickedTime).Count();
        var lastTrackSlot = boundaries.Count - 1; // clamp a click exactly at Duration into the final track
        return Math.Min(boundariesAtOrBeforeClick, lastTrackSlot);
    }

    private void OnSplitPointsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        // Keep _selectedSplitHandleIndex valid when splits are removed.
        // Add/Replace don't change raw indices of existing entries.
        if (e.Action == NotifyCollectionChangedAction.Remove)
        {
            var removed = e.OldStartingIndex;
            if (removed == _selectedSplitHandleIndex)
            {
                _selectedSplitHandleIndex = -1;
                _selectedSegment = null;
            }
            else if (removed < _selectedSplitHandleIndex)
            {
                _selectedSplitHandleIndex--;
            }
        }
        else if (e.Action == NotifyCollectionChangedAction.Reset)
        {
            _selectedSplitHandleIndex = -1;
            _selectedSegment = null;
        }

        Rebuild();
    }

    // ─── Segment building ────────────────────────────────────────────────────

    /// <summary>
    ///     Rebuilds <see cref="_allSegments" /> from the current split points.
    ///     Preserves any names the user has already edited (matched by track number).
    ///     Called whenever the split-point list or duration changes structurally.
    /// </summary>
    private void Rebuild()
    {
        if (_duration <= TimeSpan.Zero)
        {
            DisposeSegmentCommands(_allSegments);
            _allSegments = [];
            _playback.SetSegments(_allSegments);
            RefreshVisibleSegments();
            return;
        }

        var editedTrackNames = _allSegments.ToDictionary(s => s.TrackNumber, s => s.TrackName);
        var baseName = Path.GetFileNameWithoutExtension(_filePath);

        // Strip split points at or within one audio frame (23 ms) of the file boundaries.
        // A handle dragged to Duration creates a (Duration, Duration) pair — a zero-duration
        // segment that exports as a 0-byte file. Same logic for points at Zero.
        var minGap = TimeSpan.FromMilliseconds(23);
        var ordered = SplitPoints
            .Where(t => t >= minGap && t <= _duration - minGap)
            .OrderBy(t => t)
            .ToList();

        var boundaries = new List<TimeSpan>(ordered.Count + 2) { TimeSpan.Zero };
        boundaries.AddRange(ordered);
        boundaries.Add(_duration);

        var prevSegments = _allSegments;
        _allSegments = boundaries
            .Zip(boundaries.Skip(1), (start, end) => (Start: start, End: end))
            .Select((seg, idx) =>
            {
                var trackNumber = idx + 1;
                var defaultName = string.IsNullOrEmpty(baseName)
                    ? $"Track {trackNumber:D2}"
                    : $"{baseName} {trackNumber:D2}";

                var vm = new TrackSegmentViewModel
                {
                    TrackNumber = trackNumber,
                    Start = seg.Start,
                    End = seg.End,
                    TrackName = editedTrackNames.TryGetValue(trackNumber, out var n) ? n : defaultName
                };
                vm.PlayCommand = ReactiveCommand.Create(() => _playback.TogglePlay(vm), _canPlay);
                vm.StopCommand = _playback.StopCommand;
                return vm;
            })
            .ToList();

        // Dispose old commands after building the new list so the new segments are ready
        // before subscriptions from the old ones are released.
        DisposeSegmentCommands(prevSegments);

        _playback.SetSegments(_allSegments);
        RefreshVisibleSegments();
    }

    /// <summary>
    ///     Filters <see cref="_allSegments" /> to the current view range and updates
    ///     <see cref="VisibleTrackSegments" />.  Reuses existing VM instances so that
    ///     user-edited <see cref="TrackSegmentViewModel.TrackName" /> values survive zoom/pan.
    /// </summary>
    private void RefreshVisibleSegments()
    {
        if (_allSegments.Count == 0)
        {
            _syncingSelection = true;
            try
            {
                VisibleTrackSegments = [];
                _selectedSegment = null;
                _selectedSplitHandleIndex = -1;
                this.RaisePropertyChanged(nameof(SelectedSegment));
                this.RaisePropertyChanged(nameof(HighlightStart));
                this.RaisePropertyChanged(nameof(HighlightEnd));
                this.RaisePropertyChanged(nameof(SelectedSplitHandleIndex));
            }
            finally
            {
                _syncingSelection = false;
            }

            return;
        }

        var viewStart = _viewStart;
        var viewEnd = _viewEnd > TimeSpan.Zero ? _viewEnd : _duration;

        _playback.RefreshFlags();

        _syncingSelection = true;
        try
        {
            // Filter without recreating — preserves TrackName edits across zoom/pan
            VisibleTrackSegments = _allSegments
                .Where(s => s.Start < viewEnd && s.End > viewStart)
                .ToList();

            // Restore selection
            if (_selectedSplitHandleIndex >= 0 && _selectedSplitHandleIndex < SplitPoints.Count)
            {
                var handleTime = SplitPoints[_selectedSplitHandleIndex];
                _selectedSegment = _visibleTrackSegments.FirstOrDefault(s => s.Start == handleTime);
            }
            else
            {
                var prevTrack = _selectedSegment?.TrackNumber ?? -1;
                _selectedSegment = prevTrack > 0
                    ? _visibleTrackSegments.FirstOrDefault(s => s.TrackNumber == prevTrack)
                    : null;
            }

            this.RaisePropertyChanged(nameof(SelectedSegment));
            this.RaisePropertyChanged(nameof(HighlightStart));
            this.RaisePropertyChanged(nameof(HighlightEnd));
        }
        finally
        {
            _syncingSelection = false;
        }
    }

    private static void DisposeSegmentCommands(List<TrackSegmentViewModel> segments)
    {
        foreach (var seg in segments)
        {
            (seg.PlayCommand as IDisposable)?.Dispose();
        }
    }

    // ─── Selection index helpers ──────────────────────────────────────────────

    /// <summary>
    ///     Returns the 1-based sorted track number whose start split is at raw collection
    ///     index <paramref name="rawIndex" />.  Track 1 has no start split → -1.
    /// </summary>
    private int RawHandleIndexToSortedTrackNumber(int rawIndex)
    {
        if (rawIndex < 0 || rawIndex >= SplitPoints.Count)
        {
            return -1;
        }

        var splitTime = SplitPoints[rawIndex];
        var sortedRank = SplitPoints.Count(t => t < splitTime); // 0-based rank in sorted order
        return sortedRank + 2;
    }

    /// <summary>
    ///     Returns the raw collection index of the split that starts
    ///     <paramref name="trackNumber" /> (sorted track numbers, 1-based).
    /// </summary>
    private int SortedTrackNumberToRawHandleIndex(int trackNumber)
    {
        if (trackNumber < 2 || SplitPoints.Count == 0)
        {
            return -1;
        }

        var sortedIdx = trackNumber - 2;
        var sorted = SplitPoints.OrderBy(t => t).ToList();
        if (sortedIdx >= sorted.Count)
        {
            return -1;
        }

        return SplitPoints.IndexOf(sorted[sortedIdx]);
    }
}

// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Windows.Input;
using Album.Plugin.Data.Models;
using Avalonia;
using ReactiveUI;

namespace Album.Plugin.UI.Tracks;

public class TrackViewModel(AlbumTrack track) : ReactiveObject
{
    private bool _isEditMode;

    public AlbumTrack Track { get; } = track;

    public bool IsEditMode
    {
        get => _isEditMode;
        set
        {
            this.RaiseAndSetIfChanged(ref _isEditMode, value);
            this.RaisePropertyChanged(nameof(IsNotEditMode));
            this.RaisePropertyChanged(nameof(RowPadding));
        }
    }

    public bool IsNotEditMode => !_isEditMode;

    public Thickness RowPadding => _isEditMode ? new Thickness(0, 3, 0, 3) : new Thickness(0, 10, 0, 10);

    public string EditName
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = track.Name ?? string.Empty;

    public string EditIndex
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = track.Index.ToString();

    public bool CanMoveUp
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public bool CanMoveDown
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public ICommand MoveUpCommand
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = ReactiveCommand.Create(() => { });

    public ICommand MoveDownCommand
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = ReactiveCommand.Create(() => { });

    public bool IsFingerprinted => !string.IsNullOrEmpty(Track.MbRecordingId);

    public IReadOnlyList<TrackContextActionViewModel> ContextActions { get; init; } = [];
    public bool HasContextActions => ContextActions.Count > 0;

    public void ResetEditFields()
    {
        EditName = Track.Name ?? string.Empty;
        EditIndex = Track.Index.ToString();
    }
}
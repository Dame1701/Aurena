// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Windows.Input;
using Audora.Core.Models;
using Avalonia;
using ReactiveUI;

namespace Album.Plugin.TrackList;

public class TrackViewModel(Track track) : ReactiveObject
{
    private bool _canMoveDown;
    private bool _canMoveUp;
    private string _editIndex = track.Index.ToString();
    private string _editName = track.Name ?? string.Empty;
    private bool _isEditMode;

    public Track Track { get; } = track;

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
        get => _editName;
        set => this.RaiseAndSetIfChanged(ref _editName, value);
    }

    public string EditIndex
    {
        get => _editIndex;
        set => this.RaiseAndSetIfChanged(ref _editIndex, value);
    }

    public bool CanMoveUp
    {
        get => _canMoveUp;
        set => this.RaiseAndSetIfChanged(ref _canMoveUp, value);
    }

    public bool CanMoveDown
    {
        get => _canMoveDown;
        set => this.RaiseAndSetIfChanged(ref _canMoveDown, value);
    }

    public ICommand MoveUpCommand { get; set; } = ReactiveCommand.Create(() => { });
    public ICommand MoveDownCommand { get; set; } = ReactiveCommand.Create(() => { });

    public IReadOnlyList<TrackContextActionViewModel> ContextActions { get; init; } = [];
    public bool HasContextActions => ContextActions.Count > 0;

    public void ResetEditFields()
    {
        EditName = Track.Name ?? string.Empty;
        EditIndex = Track.Index.ToString();
    }
}

// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Reactive.Linq;
using System.Windows.Input;
using Audora.Core;
using Audora.Core.Models;
using Material.Icons;
using ReactiveUI;

namespace Audora.UI;

public abstract class MediaPluginViewModel : ReactiveObject, ITrackStore
{
    private bool _isSelected;
    
    private string _operationInfo = string.Empty;
    private bool _showOperationInfoMessage;
    
    protected MediaPluginViewModel()
    {
        ChangeSortModeCommand = ReactiveCommand.Create<AlbumListSortMode>(ApplySortMode);
        ScanForMediaCommand = ReactiveCommand.Create(ScanForMedia);

        this.WhenAnyValue(x => x.OperationInfo)
            .Where(msg => !string.IsNullOrEmpty(msg))
            .Throttle(TimeSpan.FromSeconds(0.1))
            .Subscribe(_ => ShowOperationInfoMessage = false);
    }
    
    public abstract MaterialIconKind Icon { get; }
    
    public abstract string FriendlyName { get; }
    
    public abstract string PluginName { get; }
    
    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            _isSelected = value;
            this.RaisePropertyChanged();
        }
    }

    public AlbumListSortMode SortMode { get; set; } = AlbumListSortMode.Album;

    public string OperationInfo
    {
        get => _operationInfo;
        protected set
        {
            this.RaiseAndSetIfChanged(ref _operationInfo, value);
            ShowOperationInfoMessage = !string.IsNullOrEmpty(value);
        }
    }

    public bool ShowOperationInfoMessage
    {
        get => _showOperationInfoMessage;
        protected set => this.RaiseAndSetIfChanged(ref _showOperationInfoMessage, value);
    }
    
    public ICommand ChangeSortModeCommand { get; }
    public ICommand ScanForMediaCommand { get; }
    
    public abstract TrackCollection GetItem(Guid id);
    public abstract void PerformSearch(string searchTerms);
    protected abstract void ScanForMedia();
    protected abstract void SortByAlbum();
    protected abstract void SortByArtist();
    protected abstract void SortByYear();
    protected abstract void SortByDateAdded();
    
    private void ApplySortMode(AlbumListSortMode mode)
    {
        SortMode = mode;
        UpdateSort();
        this.RaisePropertyChanged(nameof(SortMode));
    }
    
    protected void UpdateSort()
    {
        switch (SortMode)
        {
            case AlbumListSortMode.Album:
                SortByAlbum();
                break;
            case AlbumListSortMode.Artist:
                SortByArtist();
                break;
            case AlbumListSortMode.Year:
                SortByYear();
                break;
            case AlbumListSortMode.DateAdded:
                SortByDateAdded();
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(SortMode), SortMode, null);
        }
    }
}
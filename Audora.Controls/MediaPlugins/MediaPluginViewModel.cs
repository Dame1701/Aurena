// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Reactive.Linq;
using System.Windows.Input;
using Audora.Core;
using Audora.Core.Models;
using Avalonia.Controls;
using Material.Icons;
using ReactiveUI;

namespace Audora.Controls.MediaPlugins;

public abstract class MediaPluginViewModel : ReactiveObject, IMediaPluginViewModel, ITrackStore
{
    public abstract MaterialIconKind Icon { get; }
    public abstract string FriendlyName { get; }
    public abstract string PluginName { get; }

    private bool _isSelected;

    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            _isSelected = value;
            this.RaisePropertyChanged();
        }
    }

    public UserControl View { get; }

    public AlbumListSortMode SortMode { get; set; } = AlbumListSortMode.Album;

    public abstract ITrackCollection GetItem(Guid id);

    public abstract MediaPlugin MediaPluginType { get; }

    private string _operationInfo = string.Empty;

    public string OperationInfo
    {
        get => _operationInfo;
        protected set
        {
            this.RaiseAndSetIfChanged(ref _operationInfo, value);
            ShowOperationInfoMessage = !string.IsNullOrEmpty(value);
        }
    }

    private bool _showOperationInfoMessage;

    public bool ShowOperationInfoMessage
    {
        get => _showOperationInfoMessage;
        protected set => this.RaiseAndSetIfChanged(ref _showOperationInfoMessage, value);
    }

    public ICommand ChangeSortModeCommand { get; }
    public ICommand ScanForMediaCommand { get; }
    public abstract void PerformSearch(string searchTerms);

    protected MediaPluginViewModel(UserControl view)
    {
        View = view;
        View.DataContext = this;

        ChangeSortModeCommand = ReactiveCommand.Create<AlbumListSortMode>(ApplySortMode);

        ScanForMediaCommand = ReactiveCommand.Create(ScanForMedia);

        this.WhenAnyValue(x => x.OperationInfo)
            .Where(msg => !string.IsNullOrEmpty(msg))
            .Throttle(TimeSpan.FromSeconds(0.1))
            .Subscribe(_ => ShowOperationInfoMessage = false);
    }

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

    public override bool Equals(object? obj)
    {
        if (ReferenceEquals(this, obj))
        {
            return true;
        }

        if (obj is not MediaPluginViewModel other)
        {
            return false;
        }

        return string.Equals(PluginName, other.PluginName, StringComparison.OrdinalIgnoreCase);
    }

    public override int GetHashCode()
    {
        return StringComparer.OrdinalIgnoreCase.GetHashCode(PluginName);
    }

    public static bool operator ==(MediaPluginViewModel? left, MediaPluginViewModel? right) =>
        Equals(left, right);

    public static bool operator !=(MediaPluginViewModel? left, MediaPluginViewModel? right) =>
        !Equals(left, right);
}
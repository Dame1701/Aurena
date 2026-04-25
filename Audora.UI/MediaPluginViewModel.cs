// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Reactive.Disposables.Fluent;
using System.Reactive.Linq;
using System.Windows.Input;
using Audora.Core.Models;
using Avalonia.Media;
using Material.Icons;
using ReactiveUI;
using Serilog;

namespace Audora.UI;

public abstract class MediaPluginViewModel : ReactiveObject, IActivatableViewModel
{
    protected MediaPluginViewModel()
    {
        ChangeSortModeCommand = ReactiveCommand.Create<AlbumListSortMode>(ApplySortMode);
        ScanForMediaCommand = ReactiveCommand.Create(ScanForMedia);

        this.WhenActivated(disposables =>
        {
            this.WhenAnyValue(x => x.OperationInfo)
                .Where(msg => !string.IsNullOrEmpty(msg))
                .Throttle(TimeSpan.FromSeconds(0.1))
                .Subscribe(_ => ShowOperationInfoMessage = false)
                .DisposeWith(disposables);

            Observable
                .StartAsync(InitialiseAsync)
                .Subscribe(_ => { }, ex => Log.Logger.Error(ex, "Plugin initialisation failed"))
                .DisposeWith(disposables);
        });
    }

    public abstract MaterialIconKind Icon { get; }

    public virtual Geometry? CustomIconGeometry => null;

    public abstract string FriendlyName { get; }

    public abstract string PluginName { get; }

    public virtual IPluginDetailsViewModel? DetailsViewModel => null;

    public virtual bool SupportsSearch => false;

    public virtual bool TriggersJukeboxMode => false;

    public bool IsSelected
    {
        get;
        set
        {
            field = value;
            this.RaisePropertyChanged();
        }
    }

    public bool IsVisible
    {
        get;
        set
        {
            field = value;
            this.RaisePropertyChanged();
        }
    } = true;

    public AlbumListSortMode SortMode
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = AlbumListSortMode.Album;

    public string OperationInfo
    {
        get;
        protected set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            ShowOperationInfoMessage = !string.IsNullOrEmpty(value);
        }
    } = string.Empty;

    public bool ShowOperationInfoMessage
    {
        get;
        protected set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public ICommand? SelectCommand { get; set; }

    public ICommand ChangeSortModeCommand { get; }
    public ICommand ScanForMediaCommand { get; }

    public ViewModelActivator Activator { get; } = new();

    protected virtual Task InitialiseAsync()
    {
        return Task.CompletedTask;
    }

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
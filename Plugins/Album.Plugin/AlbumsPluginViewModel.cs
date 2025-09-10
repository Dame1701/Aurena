// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.ObjectModel;
using System.Diagnostics;
using Album.Controls;
using Audora.Controls.MediaPlugins;
using Audora.Core.Events;
using Audora.Core.MediaLibrary;
using Audora.Core.MessageBus;
using Audora.Core.Models;
using Audora.ViewModels;
using Avalonia.Threading;
using DynamicData;
using Material.Icons;
using ReactiveUI;

namespace Album.Plugin;

public class AlbumsPluginViewModel : MediaPluginViewModel
{
    private readonly string[] _articles = ["The ", "A ", "An "];

    private readonly IMemoryMessageBus _messageBus;
    private readonly IServiceProvider _serviceProvider;

    public override MaterialIconKind Icon => MaterialIconKind.Album;
    
    public override string FriendlyName => "Albums";

    public override string PluginName => "Albums";
    
    public override MediaPlugin MediaPluginType => MediaPlugin.Album;

    public ObservableCollection<AlbumViewModel> Albums { get; } = [];
    
    public AlbumsPluginViewModel(
        IMemoryMessageBus messageBus,
        IServiceProvider serviceProvider) : base(new AlbumsPluginView())
    {
        _messageBus = messageBus;
        _messageBus.Subscribe<AlbumsAddedEvent>(AlbumsAdded);
        _messageBus.Subscribe<AlbumAddedEvent>(AlbumAdded);
        _messageBus.Subscribe<AlbumUpdatedEvent>(AlbumUpdated);
        _messageBus.Subscribe<AlbumRemovedEvent>(AlbumRemoved);

        _messageBus.Subscribe<MediaEngineFileScannedEvent>(MediaFileScanned);

        _serviceProvider = serviceProvider;
    }
    
    public void GetAlbumsFromDb()
    {
        _messageBus.Publish(new MediaLibraryRequestItemsEvent(MediaLibraryIds.AlbumMediaLibraryId));
    }

    public override ITrackCollection GetItem(Guid id)
    {
        return Albums
            .Where(x => x.Album.CollectionId == id)
            .Select(x => x.Album)
            .Single();
    }

    public override void PerformSearch(string searchterms)
    {
        Albums.Clear();
        _messageBus.Publish(new MediaLibrarySearchItemsEvent(MediaLibraryIds.AlbumMediaLibraryId, searchterms));
    }

    private void AlbumsAdded(AlbumsAddedEvent e)
    {
        Dispatcher.UIThread.InvokeAsync(() =>
        {
            try
            {
                Albums.AddRange(e.Albums
                    .Where(a => Albums.All(p => p.Album.Id != a.Id))
                    .Select(a => new AlbumViewModel(_serviceProvider, _messageBus, a)));
            }
            catch (Exception exception)
            {
                Debug.WriteLine(exception);
            }
            
            UpdateSort();
        });
    }

    private void AlbumAdded(AlbumAddedEvent e)
    {
        Dispatcher.UIThread.InvokeAsync(() =>
        {
            try
            {
                Albums.Add(new AlbumViewModel(_serviceProvider, _messageBus, e.Album));
            }
            catch (Exception exception)
            {
                Debug.WriteLine(exception);
            }
            
            UpdateSort();
        });
    }

    private void AlbumUpdated(AlbumUpdatedEvent e)
    {
        Dispatcher.UIThread.InvokeAsync(() =>
        {
            try
            {
                var existingAlbum = Albums.Single(x => x.Album.Id == e.Album.Id);
                existingAlbum.Album = e.Album;
                
                if (existingAlbum.ArtworkPath is not null)
                {
                    existingAlbum.ArtworkUpdated();
                }
                
                _messageBus.Publish(new MediaBrowserAlbumUpdatedEvent(e.Album));
            }
            catch (Exception exception)
            {
                Debug.WriteLine(exception);
            }
        });
    }

    private void AlbumRemoved(AlbumRemovedEvent e)
    {
        Dispatcher.UIThread.InvokeAsync(() =>
        {
            try
            {
                var existingAlbum = Albums.Single(x => x.Album.Id == e.Id);
                Albums.Remove(existingAlbum);
            }
            catch (Exception exception)
            {
                Debug.WriteLine(exception);
            }
        });
    }

    private void MediaFileScanned(MediaEngineFileScannedEvent e)
    {
        if (e.FilePath is not null)
        {
            OperationInfo = e.FilePath;
            this.RaisePropertyChanged(nameof(OperationInfo));
        }
    }
    
    protected override void SortByAlbum()
    {
        var sortedAlbums = Albums
            .OrderBy(a =>
            {
                var name = a.Album.Name;
                var article =
                    _articles.FirstOrDefault(x => name.StartsWith(x, StringComparison.CurrentCultureIgnoreCase));
                return article != null ? name[article.Length..] : name;
            })
            .ThenBy(a => a.Album.Year)
            .ThenBy(a => a.Album.Disc)
            .ToList();

        UpdateAlbumList(sortedAlbums);
    }

    protected override void SortByArtist()
    {
        var sortedAlbums = Albums
            .OrderBy(a =>
            {
                var name = a.Album.Artist;
                var article =
                    _articles.FirstOrDefault(x => name.StartsWith(x, StringComparison.CurrentCultureIgnoreCase));
                return article != null ? name[article.Length..] : name;
            })
            .ThenBy(a => a.Album.Year)
            .ThenBy(a => a.Album.Disc)
            .ToList();

        UpdateAlbumList(sortedAlbums);
    }

    protected override void SortByDateAdded()
    {
    }

    protected override void SortByYear()
    {
        var sortedAlbums = Albums.OrderBy(a => a.Album.Year).ToList();
        UpdateAlbumList(sortedAlbums);
    }
    
    protected override void ScanForMedia()
    {
        //_albumMediaLibrary.DirectoryPath = "/home/damien/Music";
        //var path = "/Users/damien/Music/Music/Media.localized/Music";
        var path = "/home/damien/Music";
        _messageBus.Publish(new MediaLibraryScanItemsEvent(MediaLibraryIds.AlbumMediaLibraryId, path));
    }

    private void UpdateAlbumList(List<AlbumViewModel> albums)
    {
        Albums.Clear();
        Albums.AddRange(albums);
        this.RaisePropertyChanged(nameof(Albums));
    }
}
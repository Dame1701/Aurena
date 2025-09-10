// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.ObjectModel;
using Audora.Controls.MediaPlugins;
using Audora.Core.MessageBus;
using Audora.Core.Models;
using Material.Icons;
using Podcast.Plugin.Views;

namespace Podcast.Plugin.ViewModels;

public class PodcastsPluginViewModel : MediaPluginViewModel
{
    private readonly IMemoryMessageBus _messageBus;

    public override MaterialIconKind Icon => MaterialIconKind.Podcast;

    public override string PluginName => "Podcasts";

    public override string FriendlyName => "Podcasts";
    
    public override ITrackCollection GetItem(Guid id)
    {
        throw new NotImplementedException();
    }

    public override MediaPlugin MediaPluginType => MediaPlugin.Podcast;
    
    public ObservableCollection<PodcastViewModel> Podcasts { get; } = [];
    
    public PodcastsPluginViewModel(IMemoryMessageBus messageBus) : base(new PodcastsPluginView())
    {
        _messageBus = messageBus;
    }

    public override void PerformSearch(string searchterms)
    {
        
    }

    protected override void ScanForMedia()
    {
    }

    protected override void SortByAlbum()
    {
    }

    protected override void SortByArtist()
    {
    }

    protected override void SortByYear()
    {
    }

    protected override void SortByDateAdded()
    {
    }
}
// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.ObjectModel;
using Audora.Core.MessageBus;
using Audora.UI;
using Audora.UI.Icons;
using Material.Icons;

namespace Podcast.Plugin;

public class PodcastsPluginViewModel : MediaPluginViewModel
{
    private readonly IMemoryMessageBus _messageBus;

    public PodcastsPluginViewModel(IMemoryMessageBus messageBus)
    {
        _messageBus = messageBus;
    }

    public override IconDescriptor Icon => MaterialIconKind.Podcast;

    public override string PluginName => "Podcasts";

    public override string FriendlyName => "Podcasts";

    public override bool SupportsSearch => true;

    public ObservableCollection<PodcastViewModel> Podcasts { get; } = [];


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
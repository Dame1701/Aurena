// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Reactive.Linq;
using Audora.FileManager.FileExplorer;
using Audora.UI;
using Audora.UI.Icons;
using Material.Icons;
using ReactiveUI;

namespace Audora.FileManager;

public class FileManagerHostViewModel : MediaPluginViewModel
{
    public FileManagerHostViewModel(
        FileExplorerViewModel fileExplorer,
        IEnumerable<IMediaScanProvider> scanProviders)
    {
        FileExplorer = fileExplorer;
        ScanProviders = scanProviders.ToList();
        SelectedScanProvider = ScanProviders.FirstOrDefault();

        this.WhenAnyValue(x => x.IsSelected)
            .Where(selected => selected && FileExplorer.CurrentFolders.Count == 0)
            .Subscribe(__ => Task.Run(FileExplorer.LoadRootAsync));
    }

    public override IconDescriptor Icon => MaterialIconKind.FolderMusic;
    public override string FriendlyName => "Media Manager";
    public override string PluginName => "FileManager";

    public FileExplorerViewModel FileExplorer { get; }
    public IReadOnlyList<IMediaScanProvider> ScanProviders { get; }

    public IMediaScanProvider? SelectedScanProvider
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public int ActiveTabIndex
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public override void PerformSearch(string searchTerms)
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
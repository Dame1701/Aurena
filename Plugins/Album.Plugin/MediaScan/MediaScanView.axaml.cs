// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Reactive.Disposables.Fluent;
using Audora.UI.Reactive;
using Avalonia.Threading;
using ReactiveUI;
using ReactiveUI.Avalonia;

namespace Album.Plugin.MediaScan;

internal partial class MediaScanView : ReactiveUserControl<MediaScanViewModel>
{
    public MediaScanView()
    {
        InitializeComponent();

        this.WhenActivated(disposables =>
        {
            this.WhenAnyValue(x => x.ViewModel!.AlbumsFound)
                .Subscribe(_ => Dispatcher.UIThread.Post(
                    () => ResultsScrollViewer.ScrollToEnd(),
                    DispatcherPriority.Background))
                .DisposeWith(disposables);
        });
    }
}
// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Reactive;
using System.Reactive.Disposables.Fluent;
using Audora.UI.Common;
using ReactiveUI;
using ReactiveUI.Avalonia;
using ReactiveUI;
using ReactiveUI.Avalonia;

namespace Album.Plugin.Albums;

public partial class AlbumsPluginView : ReactiveUserControl<AlbumsPluginViewModel>
{
    public AlbumsPluginView()
    {
        InitializeComponent();

        this.WhenActivated(disposables =>
        {
            ViewModel!.ShowErrorInteraction
                .RegisterHandler(async ctx =>
                {
                    await MessageDialog.ShowAsync(this, "Delete Failed", ctx.Input, DialogSeverity.Error);
                    ctx.SetOutput(Unit.Default);
                })
                .DisposeWith(disposables);
        });
    }
}

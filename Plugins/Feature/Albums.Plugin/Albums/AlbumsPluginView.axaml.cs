// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Reactive;
using System.Reactive.Disposables.Fluent;
using Aurena.UI.Common;
using Aurena.UI.Reactive;
using ReactiveUI.Avalonia;

namespace Albums.Plugin.Albums;

internal partial class AlbumsPluginView : ReactiveUserControl<AlbumsPluginViewModel>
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
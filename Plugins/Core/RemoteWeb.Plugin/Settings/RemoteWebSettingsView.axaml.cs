// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Reactive;
using System.Reactive.Disposables;
using Aurena.UI.Common;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Avalonia.Platform.Storage;
using ReactiveUI;

namespace RemoteWeb.Plugin;

internal partial class RemoteWebSettingsView : UserControl
{
    private IDisposable? _interactions;

    public RemoteWebSettingsView()
    {
        InitializeComponent();
    }

    private void InitializeComponent()
    {
        AvaloniaXamlLoader.Load(this);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (DataContext is RemoteWebSettingsViewModel vm)
        {
            _interactions = new CompositeDisposable(
                vm.BrowseCertInteraction.RegisterHandler(HandleBrowseCert),
                vm.SelectCertFolderInteraction.RegisterHandler(HandleSelectCertFolder),
                vm.ConfirmOverwriteInteraction.RegisterHandler(HandleConfirmOverwrite),
                vm.ShowConnectInteraction.RegisterHandler(HandleShowConnect)
            );
        }
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _interactions?.Dispose();
        _interactions = null;
    }

    private async Task HandleBrowseCert(IInteractionContext<Unit, string?> context)
    {
        var topLevel = TopLevel.GetTopLevel(this);
        if (topLevel is null)
        {
            context.SetOutput(null);
            return;
        }

        var homeFolder = await topLevel.StorageProvider.TryGetFolderFromPathAsync(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));

        var files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Select Certificate",
            AllowMultiple = false,
            SuggestedStartLocation = homeFolder,
            FileTypeFilter =
            [
                new FilePickerFileType("PFX Certificate")
                {
                    Patterns = ["*.pfx", "*.p12"]
                },
                new FilePickerFileType("All Files")
                {
                    Patterns = ["*"]
                }
            ]
        });

        context.SetOutput(files.Count > 0 ? files[0].Path.LocalPath : null);
    }

    private async Task HandleSelectCertFolder(IInteractionContext<Unit, string?> context)
    {
        var topLevel = TopLevel.GetTopLevel(this);
        if (topLevel is null)
        {
            context.SetOutput(null);
            return;
        }

        var homeFolder = await topLevel.StorageProvider.TryGetFolderFromPathAsync(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));

        var folders = await topLevel.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "Select folder for certificates",
            AllowMultiple = false,
            SuggestedStartLocation = homeFolder
        });

        context.SetOutput(folders.Count > 0 ? folders[0].Path.LocalPath : null);
    }

    private async Task HandleConfirmOverwrite(IInteractionContext<string, bool> context)
    {
        var owner = (TopLevel.GetTopLevel(this) as Window)!;
        var dialog = new ConfirmationDialog(context.Input);
        var confirmed = await dialog.ShowDialog<bool?>(owner);
        context.SetOutput(confirmed is true);
    }

    private async Task HandleShowConnect(IInteractionContext<string, Unit> context)
    {
        if (TopLevel.GetTopLevel(this) is Window owner)
        {
            await new ConnectQrDialog(context.Input).ShowDialog(owner);
        }

        context.SetOutput(Unit.Default);
    }
}
// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.UI.Common;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using ReactiveUI.Avalonia;

namespace Podcast.Plugin.Podcasts;

internal partial class PodcastContextMenuButton : ReactiveUserControl<PodcastFeedViewModel>
{
    private PodcastFeedViewModel? _currentVm;

    public PodcastContextMenuButton()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => RefreshVmBindings();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        RefreshVmBindings();
        base.OnAttachedToVisualTree(e);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        ClearVmBindings();
        base.OnDetachedFromVisualTree(e);
    }

    private void RefreshVmBindings()
    {
        ClearVmBindings();
        _currentVm = DataContext as PodcastFeedViewModel;
        if (_currentVm is not { } vm)
        {
            return;
        }

        vm.ConfirmUnsubscribe = () => MessageDialog.ShowConfirmAsync(
            this,
            "Unsubscribe",
            $"Unsubscribing from “{vm.Name}” will also delete any episodes you have downloaded "
            + "for this podcast.\n\nDo you want to continue?");

        vm.PickMediaPool = (pools, current) => ChangeMediaPoolDialog.ShowAsync(pools, current);
    }

    private void ClearVmBindings()
    {
        if (_currentVm is not { } vm)
        {
            return;
        }

        vm.ConfirmUnsubscribe = null;
        vm.PickMediaPool = null;
        _currentVm = null;
    }

    private void Button_OnClick(object? sender, RoutedEventArgs e)
    {
        e.Handled = true;
        PodcastContextMenu?.Open(sender as Control);
    }
}
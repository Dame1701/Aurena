// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.UI.Common;
using Avalonia.Markup.Xaml;
using ReactiveUI.Avalonia;

namespace AudioTransformation.Plugin.CdRipper;

internal partial class DiscView : ReactiveUserControl<RipperPluginViewModel>
{
    public DiscView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => WireDialogs();
    }

    private void InitializeComponent()
    {
        AvaloniaXamlLoader.Load(this);
    }

    // The confirmation lives here rather than in the view-model so the rip path stays unit-testable — the
    // view-model just asks a Func it may or may not have been handed.
    private void WireDialogs()
    {
        if (DataContext is not RipperPluginViewModel vm)
        {
            return;
        }

        vm.ConfirmUnnamedRip = () => MessageDialog.ShowConfirmAsync(
            this,
            "Rip without album details?",
            "This disc could not be identified online, so it will be filed as “Unknown Album” by "
            + "“Unknown Artist” with numbered track names.\n\n"
            + "You can fill the album, artist and track names in first, or rip now and edit them later.\n\n"
            + "Rip anyway?");
    }
}
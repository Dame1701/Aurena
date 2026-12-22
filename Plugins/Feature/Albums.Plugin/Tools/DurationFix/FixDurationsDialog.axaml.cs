// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.UI.Common;
using Microsoft.Extensions.Logging;

namespace Albums.Plugin.Tools.DurationFix;

internal partial class FixDurationsDialog : WindowDialog
{
    public FixDurationsDialog()
    {
        InitializeComponent();
    }

    public static async Task ShowAsync(
        FixDurationsViewModel vm,
        Func<IProgress<DurationFixProgress>, CancellationToken, Task<DurationFixResult>> run,
        ILogger logger)
    {
        var dialog = new FixDurationsDialog
        {
            DataContext = vm
        };

        vm.CloseCommand.Subscribe(_ => dialog.Close());

        // Start work in background before showing the dialog so it's running while the
        // dialog is open.
        _ = vm.RunAsync(run, logger);

        await dialog.ShowModalAsync();
    }
}
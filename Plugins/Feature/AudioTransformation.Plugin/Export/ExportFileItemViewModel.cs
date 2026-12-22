// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Reactive;
using Aurena.Core.Abstractions;
using Aurena.UI;
using ReactiveUI;

namespace AudioTransformation.Plugin.Export;

/// <summary>
///     One row in the export dialog's file list: the track it stands for, the output file name it will be
///     written as (renumbered and re-extensioned by the dialog as the format or the list changes), and the
///     command to drop it from the export. Removing a row narrows both what is exported and what the playlist
///     lists — the dialog carries the surviving rows' track ids back to the submitter.
/// </summary>
internal sealed class ExportFileItemViewModel : ViewModelBase
{
    public ExportFileItemViewModel(ITrack track, Action<ExportFileItemViewModel> remove)
    {
        Track = track;
        RemoveCommand = ReactiveCommand.Create(() => remove(this));
    }

    /// <summary>The real, path-bearing track this row exports — its id is what flows back to the submitter.</summary>
    public ITrack Track { get; }

    /// <summary>The output file name, kept in step with the chosen format and the row's live position.</summary>
    public string FileName
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public ReactiveCommand<Unit, Unit> RemoveCommand { get; }
}
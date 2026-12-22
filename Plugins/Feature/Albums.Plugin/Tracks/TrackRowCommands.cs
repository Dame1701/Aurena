// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Windows.Input;
using ReactiveUI;

namespace Albums.Plugin.Tracks;

// What the row's buttons do. Given when the row is built so a row is never left with buttons that silently do
// nothing; None is for rows shown without a list behind them.
internal sealed record TrackRowCommands(
    ICommand MoveUp, ICommand MoveDown, ICommand OpenSidecarEditor, ICommand ShowInfo)
{
    internal static readonly TrackRowCommands None = new(
        ReactiveCommand.Create(() => { }), ReactiveCommand.Create(() => { }),
        ReactiveCommand.Create(() => { }), ReactiveCommand.Create(() => { }));
}

// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Windows.Input;
using Aurena.Core.Models;
using ReactiveUI;

namespace Aurena.UI.Editors;

/// <summary>
///     The settings body for a <see cref="PoolKind.LocalFolder" /> pool: a root folder plus a Browse button.
///     The path-validity and overlap checks stay on the editor (they need the whole pool list); this VM just
///     owns the raw input the editor validates.
/// </summary>
public sealed class LocalPoolSettingsViewModel(ICommand browseCommand) : PoolTypeSettingsViewModel
{
    public override PoolKind Kind => PoolKind.LocalFolder;

    public string RootPath
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    // Supplied by the editor so the child view's Browse button reaches the folder picker (which lives in
    // the editor view's code-behind) and writes the chosen path back into RootPath.
    public ICommand BrowseCommand { get; } = browseCommand;
}
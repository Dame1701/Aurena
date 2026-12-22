// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Windows.Input;
using Aurena.UI.Icons;
using ReactiveUI;

namespace Aurena.UI;

public class LibraryScanActionViewModel(ILibraryScanAction action) : ViewModelBase
{

    public string Label { get; } = action.Label;
    public string ToolTip { get; } = action.ToolTip;
    public IconDescriptor Icon { get; } = action.Icon;
    public ICommand Command { get; } = ReactiveCommand.CreateFromTask(action.ExecuteAsync);
}
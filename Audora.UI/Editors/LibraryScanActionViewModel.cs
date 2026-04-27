// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Windows.Input;
using Material.Icons;
using ReactiveUI;

namespace Audora.UI;

public class LibraryScanActionViewModel : ReactiveObject
{
    public LibraryScanActionViewModel(ILibraryScanAction action)
    {
        Label = action.Label;
        ToolTip = action.ToolTip;
        Icon = action.Icon;
        Command = ReactiveCommand.CreateFromTask(action.ExecuteAsync);
    }

    public string Label { get; }
    public string ToolTip { get; }
    public MaterialIconKind Icon { get; }
    public ICommand Command { get; }
}

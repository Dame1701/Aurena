// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Reactive.Linq;
using Avalonia;
using Avalonia.Controls;

namespace Audora.UI.Common;

public partial class WindowDialog : Window
{
    public WindowDialog()
    {
        InitializeComponent();

        this.GetObservable(WindowStateProperty).Subscribe(state =>
        {
            if (state == WindowState.Minimized)
            {
                WindowState = WindowState.Normal;
            }
        });
    }
}

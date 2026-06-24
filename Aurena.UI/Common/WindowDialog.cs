// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;

namespace Aurena.UI.Common;

// Chrome (borderless window, drop shadow, title bar, resize grip) lives in the
// shared style at Themes/Controls/WindowDialog.axaml; this type only wires up the
// drag/resize behaviour that the template's named parts expose.
public class WindowDialog : Window
{
    public WindowDialog()
    {
        this.GetObservable(WindowStateProperty).Subscribe(state =>
        {
            if (state == WindowState.Minimized)
            {
                WindowState = WindowState.Normal;
            }
        });
    }

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);

        var titleBar = e.NameScope.Find<TextBlock>("PART_TitleBar");
        if (titleBar is not null)
        {
            titleBar.PointerPressed += (_, pe) => BeginMoveDrag(pe);
        }

        var grip = e.NameScope.Find<Border>("PART_ResizeGrip");
        if (grip is not null)
        {
            grip.PointerPressed += (_, pe) => BeginResizeDrag(WindowEdge.SouthEast, pe);
        }
    }
}

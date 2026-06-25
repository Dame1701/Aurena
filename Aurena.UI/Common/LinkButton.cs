// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System;
using Avalonia;
using Avalonia.Controls;

namespace Aurena.UI.Common;

// A text hyperlink rendered as a borderless, accent-coloured button. On click it opens NavigateUri
// in the platform browser via the top-level Launcher (cross-platform: Windows/macOS/Linux). Reuses
// the base Button control template (StyleKey = Button); its flat, accent appearance comes from the
// LinkButton styles in Themes/Aurena.axaml. Used for external links such as the About box credits.
public class LinkButton : Button
{
    public static readonly StyledProperty<Uri?> NavigateUriProperty =
        AvaloniaProperty.Register<LinkButton, Uri?>(nameof(NavigateUri));

    public LinkButton()
    {
        // The flat accent styling is applied via the "link" class. Style type selectors match on
        // StyleKey (Button here, so the Semi Button template is inherited) — they can't target the
        // LinkButton type directly, so the control tags itself with the class the styles target.
        Classes.Add("link");
    }

    public Uri? NavigateUri
    {
        get => GetValue(NavigateUriProperty);
        set => SetValue(NavigateUriProperty, value);
    }

    protected override Type StyleKeyOverride => typeof(Button);

    protected override void OnClick()
    {
        base.OnClick();
        if (NavigateUri is { } uri)
        {
            TopLevel.GetTopLevel(this)?.Launcher.LaunchUriAsync(uri);
        }
    }
}

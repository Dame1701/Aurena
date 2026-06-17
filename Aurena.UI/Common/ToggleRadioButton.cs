// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Avalonia.Controls;
using Avalonia.Controls.Primitives;

namespace Aurena.UI.Common;

public class ToggleRadioButton : RadioButton
{
    public ToggleRadioButton()
    {
        // Type selectors match by StyleKey, which we redirect to ToggleButton below so this control
        // picks up the ToggleButton theme. That makes it indistinguishable from a plain ToggleButton
        // in selectors, so carry a marker class app styles can target (e.g. the checked-state fill in
        // Aurena.axaml) without also catching the transport / EQ ToggleButtons.
        Classes.Add("toggleRadio");
    }

    protected override Type StyleKeyOverride => typeof(ToggleButton);
}
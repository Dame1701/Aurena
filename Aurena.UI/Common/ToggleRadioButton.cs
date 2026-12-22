// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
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
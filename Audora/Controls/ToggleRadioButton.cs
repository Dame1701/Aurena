// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;

namespace Audora.Controls;

public class ToggleRadioButton : RadioButton
{
    protected override Type StyleKeyOverride => typeof(ToggleButton);
}
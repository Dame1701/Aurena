// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Avalonia.Controls;
using Avalonia.Controls.Primitives;

namespace Audora.UI.Common;

public class ToggleRadioButton : RadioButton
{
    protected override Type StyleKeyOverride => typeof(ToggleButton);
}
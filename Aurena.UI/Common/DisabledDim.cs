// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;

namespace Aurena.UI.Common;

/// <summary>
///     Dims whatever has been switched off, so a block that goes out of play says so at a glance rather
///     than relying on each control's own disabled paint — which the eye reads as barely a change.
///     <para>
///         The fade itself is the app-wide opacity transition (see <c>Themes/Aurena.axaml</c>); this only
///         decides <i>what</i> to dim. Nothing to apply per view: it watches the property every view is
///         already binding.
///     </para>
///     <para>
///         <b>Only the control whose own <see cref="InputElement.IsEnabled" /> was set is dimmed</b>, and
///         that is the whole design. Opacity multiplies down the tree, so dimming everything that ends up
///         disabled would darken a button inside a disabled section twice over. The obvious fix — dim
///         everything disabled, then exempt anything nested inside something disabled — was tried first
///         and is worse: an element's exemption then depends on its ancestor's state, and enabling
///         propagates down the tree, so for a few frames the parent is enabled while the child is not.
///         The child stops counting as nested, takes the dim it had been exempt from, and fades back out
///         of it — the block fades up, drops, and fades up again. Watching <see cref="InputElement.IsEnabled" />
///         has no such window: it changes once, on the one control the view actually set it on.
///     </para>
/// </summary>
public static class DisabledDim
{
    /// <summary>
    ///     What a switched-off block fades to. Low enough to be unmistakable at a glance over the
    ///     control's own disabled paint, high enough to leave it readable — 0.75 was the considered
    ///     answer and turned out to be invisible in the app.
    /// </summary>
    internal const double DisabledOpacity = 0.55;

    // Runs as the assembly loads, which is necessarily before any control it could apply to exists.
    // A style cannot express "the control this was set on" — only "every control that ended up
    // disabled" — so this is a class handler rather than a selector.
    [ModuleInitializer]
    internal static void Enable()
        => InputElement.IsEnabledProperty.Changed.AddClassHandler<Control>((control, change) =>
        {
            // IsEnabled changes only where it is set; a descendant that merely inherits the state never
            // raises it. That is exactly the distinction this needs, and it is why the dim cannot
            // compound and cannot flicker.
            control.Opacity = change.GetNewValue<bool>() ? 1d : DisabledOpacity;
        });
}

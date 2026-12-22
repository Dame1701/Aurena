// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Reactive;

namespace Aurena.UI.Common;

/// <summary>
///     Fades a control in and out instead of having it blink into and out of existence. Bind it exactly
///     where <see cref="Visual.IsVisible" /> would have been bound:
///     <code>common:Reveal.IsVisible="{CompiledBinding HasEqualiser}"</code>
///     <para>
///         It exists because <c>IsVisible</c> cannot be animated. The moment it goes false the control is
///         out of the layout and there is no frame left to fade — so something has to own the gap between
///         "still shown" and "gone", and set the flag at the right end of it.
///     </para>
///     <para>
///         <b>The fade is the app-wide opacity <see cref="Transition" />, and nothing else.</b> This
///         class only sets the target value and waits to be told it has arrived; the animation system
///         does the interpolating, on the render frame clock. Three things were tried before that and
///         each was worse: a second <see cref="Animation" /> of its own drove <c>Opacity</c> alongside
///         the transition and the control flickered twice; a delay long enough to cover the fade was a
///         private copy of a duration that lives in the style sheet, free to drift from it; and both put
///         a timing mechanism where the framework already has one.
///     </para>
///     <para>
///         <b>Height is not this control's job.</b> The space the control occupied closes smoothly when it
///         sits inside an <see cref="AnimatedHeightContentControl" />, which animates its height whenever
///         its content's does — every <c>SectionPanel</c> already hosts its content in one, so a settings
///         row fades while the panel closes the gap behind it. Outside such a host the fade still happens
///         and the space still snaps.
///     </para>
///     <para>
///         <b>Do not put this on the same element that carries a bound <c>IsEnabled</c>.</b> Both end up
///         driving <c>Opacity</c>, and an animation outranks the disabled dim rather than composing with
///         it. Reveal the row and disable what is inside it, which is how these views are arranged
///         anyway: opacity multiplies down the tree, so the two compose when they sit on different
///         elements.
///     </para>
/// </summary>
public static class Reveal
{
    /// <summary>
    ///     How long a control takes to fade in or out. Matched to the app-wide opacity transition so a
    ///     control that appears and one that merely dims move at the same speed — <c>FadeTests</c> reads
    ///     the transition's real duration and holds this to it.
    /// </summary>
    internal static readonly TimeSpan Duration = TimeSpan.FromMilliseconds(250);

    /// <summary>
    ///     Whether the control is shown. Replaces a binding to <see cref="Visual.IsVisible" /> — do not
    ///     bind both, or the two will write the same flag from different places.
    /// </summary>
    /// <remarks>
    ///     <b><see cref="bool" />?, and the nullable is load-bearing.</b> With a plain bool defaulting to
    ///     true, binding a row that starts shown assigns true over true — which is not a change, so the
    ///     handler never ran, so the control was never recorded as having a state, and its first hide was
    ///     then taken for the initial application and snapped. Every row bound to something that starts
    ///     true did that. Starting from null means the first value is always a change, whatever it is.
    /// </remarks>
    public static readonly AttachedProperty<bool?> IsVisibleProperty =
        AvaloniaProperty.RegisterAttached<Control, bool?>("IsVisible", typeof(Reveal));

    // The fade currently running out, disposed if the value flips back before it finishes — so a row
    // shown again mid-hide is not removed from the layout by the run it interrupted.
    private static readonly AttachedProperty<IDisposable?> RunningProperty =
        AvaloniaProperty.RegisterAttached<Control, IDisposable?>("Running", typeof(Reveal));

    static Reveal() => IsVisibleProperty.Changed.AddClassHandler<Control>(OnIsVisibleChanged);

    public static bool? GetIsVisible(Control control) => control.GetValue(IsVisibleProperty);

    public static void SetIsVisible(Control control, bool? value) => control.SetValue(IsVisibleProperty, value);

    private static void OnIsVisibleChanged(Control control, AvaloniaPropertyChangedEventArgs change)
    {
        var shown = change.GetNewValue<bool?>() ?? true;

        control.GetValue(RunningProperty)?.Dispose();
        control.SetValue(RunningProperty, null);

        // The state a control starts in is not a change worth animating: a page whose every conditional
        // row fades up on load looks like one that has not finished arriving. Recognised by the value it
        // is coming FROM — null, meaning nothing has been applied yet — rather than by IsLoaded, which
        // was the first attempt and was wrong for the case that matters most: a row that starts hidden is
        // never measured, so it never loads, so its first appearance snapped.
        if (change.GetOldValue<bool?>() is null)
        {
            control.Opacity = shown ? 1d : 0d;
            control.IsVisible = shown;
            return;
        }

        if (shown)
        {
            Show(control);
            return;
        }

        Hide(control);
    }

    private static void Show(Control control)
    {
        // Into the layout first, still at whatever the interrupted fade left: a control cannot fade in
        // from outside the layout, and the frame it spends there faint is the frame its host uses to
        // grow around it. Then the target, which the transition carries it to.
        control.IsVisible = true;
        control.Opacity = 1d;
    }

    private static void Hide(Control control)
    {
        control.Opacity = 0d;

        // Out of the layout when the fade has actually arrived at zero, watched rather than timed — the
        // transition owns how long it takes and this has no opinion about it.
        //
        // Subscribed AFTER the assignment above, and that is the whole trick. Assigning notifies
        // subscribers with the target value straight away, before the transition takes over and starts
        // interpolating from where the control was; an observer that saw that first notification would
        // remove the control on the same pass and there would be no fade at all. By subscribing second,
        // the first value this sees is either an interpolated frame — or, for a control with no
        // transition, the resting zero, which is exactly when it should go.
        var subscription = control
            .GetObservable(Visual.OpacityProperty)
            .Subscribe(new AnonymousObserver<double>(opacity =>
            {
                // Sub-pixel opacity is imperceptible, and holding out for exact zero would keep the
                // space open for the last frame of every fade.
                if (opacity > 0.01d)
                {
                    return;
                }

                control.IsVisible = false;
                control.GetValue(RunningProperty)?.Dispose();
                control.SetValue(RunningProperty, null);
            }));

        control.SetValue(RunningProperty, subscription);
    }

}

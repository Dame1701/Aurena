// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Windows.Input;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Styling;

namespace Aurena.Hosts.Workflows;

/// <summary>
///     Plays an exit on a control when <see cref="LeavingProperty" /> flips true — the row collapses its height to
///     zero and fades, so a finishing workflow slides out of the Active list and the rows below close up. When the
///     animation finishes it runs <see cref="CompletedCommandProperty" />, so the row is moved to the finished
///     list exactly on completion — the archive is driven by the animation, not a guessed delay.
/// </summary>
internal sealed class SlideOut
{
    private static readonly TimeSpan Duration = TimeSpan.FromMilliseconds(700);

    /// <summary>Set true to play the exit. Bound to the row's <c>IsLeaving</c>.</summary>
    public static readonly AttachedProperty<bool> LeavingProperty =
        AvaloniaProperty.RegisterAttached<SlideOut, Control, bool>("Leaving");

    /// <summary>Run once the exit animation completes — the row's archive command.</summary>
    public static readonly AttachedProperty<ICommand?> CompletedCommandProperty =
        AvaloniaProperty.RegisterAttached<SlideOut, Control, ICommand?>("CompletedCommand");

    static SlideOut()
    {
        LeavingProperty.Changed.AddClassHandler<Control>((target, e) =>
        {
            if ((bool)e.NewValue!)
            {
                _ = PlayAsync(target);
            }
        });
    }

    private SlideOut()
    {
    }

    public static void SetLeaving(Control target, bool value) => target.SetValue(LeavingProperty, value);

    public static bool GetLeaving(Control target) => target.GetValue(LeavingProperty);

    public static void SetCompletedCommand(Control target, ICommand? value) =>
        target.SetValue(CompletedCommandProperty, value);

    public static ICommand? GetCompletedCommand(Control target) => target.GetValue(CompletedCommandProperty);

    private static async Task PlayAsync(Control target)
    {
        // Clip so the row's content is masked as its height shrinks to nothing.
        target.ClipToBounds = true;
        var from = target.Bounds.Height;

        var animation = new Animation
        {
            Duration = Duration,
            FillMode = FillMode.Forward,
            Easing = new CubicEaseIn(),
            Children =
            {
                new KeyFrame
                {
                    Cue = new Cue(0d),
                    Setters =
                    {
                        new Setter(Layoutable.MaxHeightProperty, from),
                        new Setter(Visual.OpacityProperty, 1d)
                    }
                },
                new KeyFrame
                {
                    Cue = new Cue(1d),
                    Setters =
                    {
                        new Setter(Layoutable.MaxHeightProperty, 0d),
                        new Setter(Visual.OpacityProperty, 0d)
                    }
                }
            }
        };

        await animation.RunAsync(target);

        var command = target.GetValue(CompletedCommandProperty);
        if (command?.CanExecute(null) == true)
        {
            command.Execute(null);
        }
    }
}
// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Avalonia;
using Avalonia.Controls;

namespace Aurena.UI.Onboarding;

// Attached property that registers a control under a string key so the onboarding overlay can find it and
// spotlight its on-screen bounds. A contributor stamps its own tab/control (e.g. AnchorKey="albums") and
// contributes the matching IOnboardingStep, so the tour never names another plugin's feature by hand.
//
// UI-thread only: attached-property changes and the overlay's Resolve reads both run on the UI thread, so a
// plain dictionary needs no locking. A control unregisters when its key changes/clears or it leaves the
// visual tree, so a recycled or removed control never lingers as a stale anchor.
public static class OnboardingAnchors
{
    private static readonly Dictionary<string, Control> Registry = new();

    public static readonly AttachedProperty<string?> AnchorKeyProperty =
        AvaloniaProperty.RegisterAttached<Control, string?>("AnchorKey", typeof(OnboardingAnchors));

    static OnboardingAnchors()
    {
        AnchorKeyProperty.Changed.AddClassHandler<Control>(OnAnchorKeyChanged);
    }

    public static void SetAnchorKey(Control target, string? value)
        => target.SetValue(AnchorKeyProperty, value);

    public static string? GetAnchorKey(Control target)
        => target.GetValue(AnchorKeyProperty);

    /// <summary>The control currently registered under <paramref name="key" />, or null if none.</summary>
    public static Control? Resolve(string key)
        => Registry.GetValueOrDefault(key);

    private static void OnAnchorKeyChanged(Control control, AvaloniaPropertyChangedEventArgs args)
    {
        // Drop the old mapping only if this control still owns it (a re-key mustn't evict a different control
        // that meanwhile claimed the same key).
        if (args.OldValue is string oldKey && oldKey.Length > 0 && Registry.GetValueOrDefault(oldKey) == control)
        {
            Registry.Remove(oldKey);
        }

        if (args.NewValue is string newKey && newKey.Length > 0)
        {
            Registry[newKey] = control;
            // Idempotent re-subscribe: a control whose key is set more than once wires the cleanup once.
            control.DetachedFromVisualTree -= OnDetached;
            control.DetachedFromVisualTree += OnDetached;
        }
    }

    private static void OnDetached(object? sender, VisualTreeAttachmentEventArgs e)
    {
        if (sender is Control control
            && GetAnchorKey(control) is { Length: > 0 } key
            && Registry.GetValueOrDefault(key) == control)
        {
            Registry.Remove(key);
        }
    }
}
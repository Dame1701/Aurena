// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Interactivity;

namespace Aurena.UI.Common;

/// <summary>
/// A compact <c>[value − +]</c> integer stepper. Self-contained: it owns clamping to
/// [<see cref="Minimum"/>, <see cref="Maximum"/>] and disables each button when its bound is reached,
/// so the host view-model keeps only the bound <see cref="Value"/> — no increment/decrement commands.
/// Shared by the Crossfade and Jukebox-cooldown settings rows. Look/template live in Themes/Controls/NumericStepper.axaml.
/// </summary>
public class NumericStepper : TemplatedControl
{
    public static readonly StyledProperty<int> ValueProperty =
        AvaloniaProperty.Register<NumericStepper, int>(nameof(Value), defaultBindingMode: BindingMode.TwoWay);

    public static readonly StyledProperty<int> MinimumProperty =
        AvaloniaProperty.Register<NumericStepper, int>(nameof(Minimum));

    public static readonly StyledProperty<int> MaximumProperty =
        AvaloniaProperty.Register<NumericStepper, int>(nameof(Maximum), 100);

    public static readonly StyledProperty<int> StepProperty =
        AvaloniaProperty.Register<NumericStepper, int>(nameof(Step), 1);

    public static readonly StyledProperty<double> ValueWidthProperty =
        AvaloniaProperty.Register<NumericStepper, double>(nameof(ValueWidth), 30);

    public static readonly StyledProperty<object?> DecrementToolTipProperty =
        AvaloniaProperty.Register<NumericStepper, object?>(nameof(DecrementToolTip));

    public static readonly StyledProperty<object?> IncrementToolTipProperty =
        AvaloniaProperty.Register<NumericStepper, object?>(nameof(IncrementToolTip));

    private Button? _decrement;
    private Button? _increment;

    public int Value
    {
        get => GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    public int Minimum
    {
        get => GetValue(MinimumProperty);
        set => SetValue(MinimumProperty, value);
    }

    public int Maximum
    {
        get => GetValue(MaximumProperty);
        set => SetValue(MaximumProperty, value);
    }

    public int Step
    {
        get => GetValue(StepProperty);
        set => SetValue(StepProperty, value);
    }

    public double ValueWidth
    {
        get => GetValue(ValueWidthProperty);
        set => SetValue(ValueWidthProperty, value);
    }

    public object? DecrementToolTip
    {
        get => GetValue(DecrementToolTipProperty);
        set => SetValue(DecrementToolTipProperty, value);
    }

    public object? IncrementToolTip
    {
        get => GetValue(IncrementToolTipProperty);
        set => SetValue(IncrementToolTipProperty, value);
    }

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);

        if (_decrement is not null)
        {
            _decrement.Click -= OnDecrement;
        }

        if (_increment is not null)
        {
            _increment.Click -= OnIncrement;
        }

        _decrement = e.NameScope.Find<Button>("PART_Decrement");
        _increment = e.NameScope.Find<Button>("PART_Increment");

        if (_decrement is not null)
        {
            _decrement.Click += OnDecrement;
        }

        if (_increment is not null)
        {
            _increment.Click += OnIncrement;
        }

        UpdateButtonStates();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ValueProperty || change.Property == MinimumProperty ||
            change.Property == MaximumProperty)
        {
            UpdateButtonStates();
        }
    }

    private void OnDecrement(object? sender, RoutedEventArgs e) => Value = Math.Max(Minimum, Value - Step);

    private void OnIncrement(object? sender, RoutedEventArgs e) => Value = Math.Min(Maximum, Value + Step);

    // Gate each button at its bound (mirrors the old per-VM CanExecute). Setting the button's own
    // IsEnabled is independent of inherited enabled-state, so a disabled parent row still wins.
    private void UpdateButtonStates()
    {
        if (_decrement is not null)
        {
            _decrement.IsEnabled = Value > Minimum;
        }

        if (_increment is not null)
        {
            _increment.IsEnabled = Value < Maximum;
        }
    }
}

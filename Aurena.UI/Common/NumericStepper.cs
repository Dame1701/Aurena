// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace Aurena.UI.Common;

/// <summary>
///     A compact <c>[value − +]</c> integer stepper. Self-contained: it owns clamping to
///     [<see cref="Minimum" />, <see cref="Maximum" />] and disables each button when its bound is reached,
///     so the host view-model keeps only the bound <see cref="Value" /> — no increment/decrement commands.
///     The value cell is an editable, digits-only text box (commits on Enter / focus loss, then re-clamps),
///     so a value can be typed directly as well as stepped.
///     Shared by the Crossfade and Jukebox-cooldown settings rows. Look/template live in
///     Themes/Controls/NumericStepper.axaml.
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
        AvaloniaProperty.Register<NumericStepper, double>(nameof(ValueWidth), 24);

    public static readonly StyledProperty<object?> DecrementToolTipProperty =
        AvaloniaProperty.Register<NumericStepper, object?>(nameof(DecrementToolTip));

    public static readonly StyledProperty<object?> IncrementToolTipProperty =
        AvaloniaProperty.Register<NumericStepper, object?>(nameof(IncrementToolTip));

    private Button? _decrement;
    private Button? _increment;
    private TextBox? _text;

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

    /// <summary>
    ///     Minimum width of the value cell (its floor when content is short — a digit or two). The cell
    ///     otherwise grows and shrinks to fit the typed number.
    /// </summary>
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

        if (_text is not null)
        {
            _text.RemoveHandler(TextInputEvent, OnTextInput);
            _text.LostFocus -= OnTextLostFocus;
            _text.KeyDown -= OnTextKeyDown;
        }

        _decrement = e.NameScope.Find<Button>("PART_Decrement");
        _increment = e.NameScope.Find<Button>("PART_Increment");
        _text = e.NameScope.Find<TextBox>("PART_Text");

        if (_decrement is not null)
        {
            _decrement.Click += OnDecrement;
        }

        if (_increment is not null)
        {
            _increment.Click += OnIncrement;
        }

        if (_text is not null)
        {
            // Tunnel so digit-only filtering runs before the TextBox consumes the keystroke.
            _text.AddHandler(TextInputEvent, OnTextInput, RoutingStrategies.Tunnel);
            _text.LostFocus += OnTextLostFocus;
            _text.KeyDown += OnTextKeyDown;
            // Select-all on focus so a click-then-type replaces the value. Lambda (no detach needed):
            // a re-template discards this TextBox and its handler together.
            _text.GotFocus += (_, _) => _text?.SelectAll();
        }

        SyncText();
        UpdateButtonStates();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ValueProperty)
        {
            SyncText();
        }

        if (change.Property == ValueProperty || change.Property == MinimumProperty ||
            change.Property == MaximumProperty)
        {
            UpdateButtonStates();
        }
    }

    private void OnDecrement(object? sender, RoutedEventArgs e) => Value = Math.Max(Minimum, Value - Step);

    private void OnIncrement(object? sender, RoutedEventArgs e) => Value = Math.Min(Maximum, Value + Step);

    // Reject any keystroke that isn't a digit (allowing a leading minus only when negatives are in
    // range), so the cell stays numeric as the user types. Pasted junk is caught on commit instead.
    private void OnTextInput(object? sender, TextInputEventArgs e)
    {
        if (string.IsNullOrEmpty(e.Text))
        {
            return;
        }

        foreach (var ch in e.Text)
        {
            if (char.IsDigit(ch) || ch == '-' && Minimum < 0)
            {
                continue;
            }

            e.Handled = true;
            return;
        }
    }

    private void OnTextLostFocus(object? sender, RoutedEventArgs e) => CommitText();

    private void OnTextKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            CommitText();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            SyncText();
            e.Handled = true;
        }
    }

    // Parse the typed text and clamp into range; unparseable or empty input reverts to the last value.
    // Either way the cell is re-synced so it always shows the committed (clamped) number.
    private void CommitText()
    {
        if (_text is not null && int.TryParse(_text.Text, out var parsed))
        {
            Value = Math.Clamp(parsed, Minimum, Maximum);
        }

        SyncText();
    }

    private void SyncText()
    {
        if (_text is not null && _text.Text != Value.ToString())
        {
            _text.Text = Value.ToString();
        }
    }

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
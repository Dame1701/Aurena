// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Avalonia;
using ReactiveUI;

namespace AudioTransformation.Plugin.Encoding;

/// <summary>
///     Generic item for a segmented toggle-button strip. Mirrors the shape of
///     <see cref="FormatSelectorItemViewModel" /> so the same ToggleRadioButton
///     DataTemplate can be reused for any set of options.
/// </summary>
internal class SegmentedButtonItem(string label, Action onSelected, bool isFirst, bool isLast)
    : ReactiveObject
{

    public string Label { get; } = label;
    public CornerRadius CornerRadius { get; } = (isFirst, isLast) switch
    {
        (true, true) => new CornerRadius(5),
        (true, false) => new CornerRadius(5, 0, 0, 5),
        (false, true) => new CornerRadius(0, 5, 5, 0),
        _ => new CornerRadius(0)
    };
    public Thickness BorderThickness { get; } = (isFirst, isLast) switch
    {
        (true, true) => new Thickness(0),
        (true, false) => new Thickness(0, 0, 0.5, 0),
        (false, true) => new Thickness(0.5, 0, 0, 0),
        _ => new Thickness(0.5, 0, 0.5, 0)
    };

    public bool IsEnabled
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = true;

    public bool IsSelected
    {
        get;
        set
        {
            var old = field;
            this.RaiseAndSetIfChanged(ref field, value);
            if (value && !old)
            {
                onSelected();
            }
        }
    }
}
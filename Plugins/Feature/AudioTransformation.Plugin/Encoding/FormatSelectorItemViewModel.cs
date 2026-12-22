// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.UI;
using Avalonia;
using ReactiveUI;

namespace AudioTransformation.Plugin.Encoding;

/// <summary>
///     Wraps an <see cref="IEncodingFormatDescriptor" /> for use in the format selector
///     strip.  Exposes <see cref="IsSelected" /> so the ToggleRadioButton can bind to it,
///     and pre-computed <see cref="CornerRadius" /> / <see cref="BorderThickness" /> so the
///     segmented-button corner styling is applied via bindable properties rather than CSS classes
///     (which are not bindable in Avalonia).
/// </summary>
internal class FormatSelectorItemViewModel(IEncodingFormatDescriptor descriptor,
    Action<IEncodingFormatDescriptor> onSelected,
    bool isFirst,
    bool isLast)
    : ViewModelBase
{

    public IEncodingFormatDescriptor Descriptor { get; } = descriptor;
    public string DisplayName => Descriptor.DisplayName;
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

    public bool IsSelected
    {
        get;
        set
        {
            var old = field;
            this.RaiseAndSetIfChanged(ref field, value);
            if (value && !old)
            {
                onSelected(Descriptor);
            }
        }
    }
}
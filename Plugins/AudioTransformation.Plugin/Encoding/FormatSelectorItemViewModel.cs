// --------------------------------------------------------------
//  Copyright (c) 2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Avalonia;
using ReactiveUI;
using AudioTransformation.Plugin.Encoding;

namespace AudioTransformation.Plugin.Encoding;

/// <summary>
///     Wraps an <see cref="IEncodingFormatDescriptor" /> for use in the format selector
///     strip.  Exposes <see cref="IsSelected" /> so the ToggleRadioButton can bind to it,
///     and pre-computed <see cref="CornerRadius" /> / <see cref="BorderThickness" /> so the
///     segmented-button corner styling is applied via bindable properties rather than CSS classes
///     (which are not bindable in Avalonia).
/// </summary>
public class FormatSelectorItemViewModel : ReactiveObject
{
    private readonly Action<IEncodingFormatDescriptor> _onSelected;
    private bool _isSelected;

    public FormatSelectorItemViewModel(
        IEncodingFormatDescriptor descriptor,
        Action<IEncodingFormatDescriptor> onSelected,
        bool isFirst,
        bool isLast)
    {
        Descriptor = descriptor;
        _onSelected = onSelected;

        CornerRadius = (isFirst, isLast) switch
        {
            (true, true) => new CornerRadius(5),
            (true, false) => new CornerRadius(5, 0, 0, 5),
            (false, true) => new CornerRadius(0, 5, 5, 0),
            _ => new CornerRadius(0)
        };

        BorderThickness = (isFirst, isLast) switch
        {
            (true, true) => new Thickness(0),
            (true, false) => new Thickness(0, 0, 0.5, 0),
            (false, true) => new Thickness(0.5, 0, 0, 0),
            _ => new Thickness(0.5, 0, 0.5, 0)
        };
    }

    public IEncodingFormatDescriptor Descriptor { get; }
    public string DisplayName => Descriptor.DisplayName;
    public CornerRadius CornerRadius { get; }
    public Thickness BorderThickness { get; }

    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            var old = _isSelected;
            this.RaiseAndSetIfChanged(ref _isSelected, value);
            if (value && !old)
            {
                _onSelected(Descriptor);
            }
        }
    }
}
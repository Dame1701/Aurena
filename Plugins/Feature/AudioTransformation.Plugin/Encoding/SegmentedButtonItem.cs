// --------------------------------------------------------------
//  Copyright (c) 2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Avalonia;
using ReactiveUI;

namespace AudioTransformation.Plugin.Encoding;

/// <summary>
///     Generic item for a segmented toggle-button strip. Mirrors the shape of
///     <see cref="FormatSelectorItemViewModel" /> so the same ToggleRadioButton
///     DataTemplate can be reused for any set of options.
/// </summary>
internal class SegmentedButtonItem : ReactiveObject
{
    private readonly Action _onSelected;
    private bool _isSelected;

    public SegmentedButtonItem(string label, Action onSelected, bool isFirst, bool isLast)
    {
        Label = label;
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

    public string Label { get; }
    public CornerRadius CornerRadius { get; }
    public Thickness BorderThickness { get; }

    public bool IsEnabled
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = true;

    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            var old = _isSelected;
            this.RaiseAndSetIfChanged(ref _isSelected, value);
            if (value && !old)
            {
                _onSelected();
            }
        }
    }
}
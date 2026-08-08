// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Aurena.Core.Configuration;
using Avalonia;
using ReactiveUI;

namespace Aurena.UI.Editors;

/// <summary>
///     One segment of the Media Scan concurrency selector strip — a preset (or Manual) rendered as a joined
///     ToggleRadioButton. Mirrors the encoding editor's FormatSelectorItemViewModel: exposes
///     <see cref="IsSelected" /> for the radio binding and pre-computed <see cref="CornerRadius" /> /
///     <see cref="BorderThickness" /> so the segmented look comes from bindable properties (Avalonia classes
///     aren't bindable).
/// </summary>
internal sealed class ConcurrencyLevelItemViewModel : ViewModelBase
{
    private readonly Action<MediaScanConcurrencyMode> _onSelected;
    private bool _isSelected;

    public ConcurrencyLevelItemViewModel(
        MediaScanConcurrencyMode mode,
        string displayName,
        Action<MediaScanConcurrencyMode> onSelected,
        bool isFirst,
        bool isLast)
    {
        Mode = mode;
        DisplayName = displayName;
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

    public MediaScanConcurrencyMode Mode { get; }
    public string DisplayName { get; }
    public CornerRadius CornerRadius { get; }
    public Thickness BorderThickness { get; }

    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            var old = _isSelected;
            this.RaiseAndSetIfChanged(ref _isSelected, value);
            // A radio strip only ever raises the callback on the newly-selected segment; the group unchecks
            // the previous one, so guard against re-notifying on that false transition.
            if (value && !old)
            {
                _onSelected(Mode);
            }
        }
    }
}

// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;

namespace Aurena.UI.Common;

public partial class SortOptionsControl : UserControl
{
    public static readonly StyledProperty<IReadOnlyList<SortOption>> SortOptionsProperty =
        AvaloniaProperty.Register<SortOptionsControl, IReadOnlyList<SortOption>>(
            nameof(SortOptions), []);

    public static readonly StyledProperty<bool> SortDescendingProperty =
        AvaloniaProperty.Register<SortOptionsControl, bool>(nameof(SortDescending));

    public static readonly StyledProperty<bool> SortAscendingProperty =
        AvaloniaProperty.Register<SortOptionsControl, bool>(nameof(SortAscending), true);

    public static readonly StyledProperty<ICommand?> ToggleSortDirectionCommandProperty =
        AvaloniaProperty.Register<SortOptionsControl, ICommand?>(nameof(ToggleSortDirectionCommand));

    public SortOptionsControl()
    {
        InitializeComponent();
    }

    public IReadOnlyList<SortOption> SortOptions
    {
        get => GetValue(SortOptionsProperty);
        set => SetValue(SortOptionsProperty, value);
    }

    public bool SortDescending
    {
        get => GetValue(SortDescendingProperty);
        set => SetValue(SortDescendingProperty, value);
    }

    public bool SortAscending
    {
        get => GetValue(SortAscendingProperty);
        private set => SetValue(SortAscendingProperty, value);
    }

    public ICommand? ToggleSortDirectionCommand
    {
        get => GetValue(ToggleSortDirectionCommandProperty);
        set => SetValue(ToggleSortDirectionCommandProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == SortDescendingProperty)
        {
            SortAscending = !(bool)change.NewValue!;
        }
    }
}
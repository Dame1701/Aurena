// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Avalonia;
using Avalonia.Controls;

namespace Audora.UI.Common;

public partial class SortOptionsControl : UserControl
{
    public static readonly StyledProperty<IReadOnlyList<SortOption>> SortOptionsProperty =
        AvaloniaProperty.Register<SortOptionsControl, IReadOnlyList<SortOption>>(
            nameof(SortOptions), []);

    public SortOptionsControl()
    {
        InitializeComponent();
    }

    public IReadOnlyList<SortOption> SortOptions
    {
        get => GetValue(SortOptionsProperty);
        set => SetValue(SortOptionsProperty, value);
    }
}
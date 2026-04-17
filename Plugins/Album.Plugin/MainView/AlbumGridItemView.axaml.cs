// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.UI.Common;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.ReactiveUI;

namespace Album.Plugin;

public partial class AlbumGridItemView : ReactiveUserControl<AlbumGridItemViewModel>
{
    // TODO find a way to get the scrollbar width programatically
    private const double ScrollBarWidth = 18;

    public static readonly StyledProperty<double> CalculatedWidthProperty =
        AvaloniaProperty.Register<AlbumGridItemView, double>(nameof(CalculatedWidth), 100);

    public static readonly StyledProperty<double> CalculatedHeightProperty =
        AvaloniaProperty.Register<AlbumGridItemView, double>(nameof(CalculatedHeight), 100);

    private EventHandler<SizeChangedEventArgs>? _sizeChangedHandler;

    public AlbumGridItemView()
    {
        InitializeComponent();
    }

    public double MinimumItemWidth { get; set; } = 200;

    public double CalculatedWidth
    {
        get => GetValue(CalculatedWidthProperty);
        set => SetValue(CalculatedWidthProperty, value);
    }

    public double CalculatedHeight
    {
        get => GetValue(CalculatedHeightProperty);
        set => SetValue(CalculatedHeightProperty, value);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        if (DataContext is AlbumGridItemViewModel vm)
        {
            vm.ConfirmReplaceArtwork = () =>
                MessageDialog.ShowConfirmAsync(this, "Replace Artwork",
                    "This album already has artwork. Do you want to replace it?");

            vm.ConfirmDeleteAlbum = () =>
                MessageDialog.ShowConfirmAsync(this, "Delete Album",
                    $"Are you sure you want to delete \"{vm.Name}\"? This will permanently remove the album and its files from disk.");
        }

        if (Parent is ItemsRepeater itemsRepeater)
        {
            CalculateSize(itemsRepeater);

            _sizeChangedHandler = (_, _) => CalculateSize(itemsRepeater);
            itemsRepeater.SizeChanged += _sizeChangedHandler;
        }

        base.OnAttachedToVisualTree(e);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        if (DataContext is AlbumGridItemViewModel vm)
        {
            vm.ConfirmReplaceArtwork = null;
            vm.ConfirmDeleteAlbum = null;
        }

        if (Parent is ItemsRepeater itemsRepeater && _sizeChangedHandler is not null)
        {
            itemsRepeater.SizeChanged -= _sizeChangedHandler;
            _sizeChangedHandler = null;
        }

        base.OnDetachedFromVisualTree(e);
    }

    private void CalculateSize(ItemsRepeater itemsRepeater)
    {
        var actualRepeaterWidth =
            itemsRepeater.Bounds.Width - (itemsRepeater.Margin.Left + itemsRepeater.Margin.Right);

        // Margin per item
        var actualMinimumItemWidth = MinimumItemWidth + Margin.Left + Margin.Right;

        // Calculate how many items at the MinimumSize we can get on one row and round down to nearest int
        var numberOnEachRow = (int)(actualRepeaterWidth / actualMinimumItemWidth); // > 0 
        if (numberOnEachRow == 0)
        {
            numberOnEachRow = 1;
        }

        // Calculate the remainder per item to fill the space
        var remainderPerItemToFillSpace =
            (actualRepeaterWidth - numberOnEachRow * actualMinimumItemWidth) / numberOnEachRow;

        // New size is remainder plus the minimum size
        CalculatedWidth = actualMinimumItemWidth + remainderPerItemToFillSpace - ScrollBarWidth;

        var albumInfoHeight =
            AlbumInfoGrid.Bounds.Height +
            AlbumInfoGrid.Margin.Top +
            AlbumInfoGrid.Margin.Bottom;

        CalculatedHeight = CalculatedWidth + albumInfoHeight;
    }

    private void Button_OnClick(object? sender, RoutedEventArgs e)
    {
        e.Handled = true;
        AlbumContextMenu?.Open(sender as Control);
    }
}
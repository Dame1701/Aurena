// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.UI.Common;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Interactivity;
using ReactiveUI.Avalonia;

namespace Album.Plugin;

public partial class AlbumGridItemView : ReactiveUserControl<AlbumGridItemViewModel>
{
    public static readonly StyledProperty<double> CalculatedHeightProperty =
        AvaloniaProperty.Register<AlbumGridItemView, double>(nameof(CalculatedHeight), 100);

    public AlbumGridItemView()
    {
        InitializeComponent();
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

        AlbumInfoGrid.SizeChanged += (_, _) => UpdateHeight(Bounds.Width);

        PrecomputeHeight();

        base.OnAttachedToVisualTree(e);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        if (DataContext is AlbumGridItemViewModel vm)
        {
            vm.ConfirmReplaceArtwork = null;
            vm.ConfirmDeleteAlbum = null;
        }

        base.OnDetachedFromVisualTree(e);
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        UpdateHeight(e.NewSize.Width);
    }

    private void PrecomputeHeight()
    {
        if (Parent is not ItemsRepeater repeater || repeater.Bounds.Width <= 0)
            return;

        if (repeater.Layout is not UniformGridLayout uniformGrid)
            return;

        var columnCount = Math.Max(1, (int)(repeater.Bounds.Width / uniformGrid.MinItemWidth));
        var slotWidth = repeater.Bounds.Width / columnCount;
        UpdateHeight(slotWidth - Margin.Left - Margin.Right);
    }

    private void UpdateHeight(double width)
    {
        if (width <= 0)
            return;

        CalculatedHeight = width + AlbumInfoGrid.Bounds.Height + AlbumInfoGrid.Margin.Top + AlbumInfoGrid.Margin.Bottom;
    }

    private void Button_OnClick(object? sender, RoutedEventArgs e)
    {
        e.Handled = true;
        AlbumContextMenu?.Open(sender as Control);
    }
}
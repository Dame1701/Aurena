// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.ReactiveUI;

namespace Playlist.Plugin;

public partial class PlaylistGridItemView : ReactiveUserControl<PlaylistViewModel>
{
    // TODO find a way to get the scrollbar width programatically
    private const double ScrollBarWidth = 18;

    public static readonly StyledProperty<double> CalculatedWidthProperty =
        AvaloniaProperty.Register<PlaylistGridItemView, double>(nameof(CalculatedWidth), 100);

    public static readonly StyledProperty<double> CalculatedHeightProperty =
        AvaloniaProperty.Register<PlaylistGridItemView, double>(nameof(CalculatedHeight), 100);

    private EventHandler<SizeChangedEventArgs>? _sizeChangedHandler;

    public PlaylistGridItemView()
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
        if (Parent is ItemsRepeater itemsRepeater && _sizeChangedHandler is not null)
        {
            itemsRepeater.SizeChanged -= _sizeChangedHandler;
            _sizeChangedHandler = null;
        }

        base.OnDetachedFromVisualTree(e);
    }

    // ReSharper disable once UnusedMember.Local
    private void PlaylistRenameTextBox_KeyDown(object? sender, KeyEventArgs e)
    {
        if (sender is not TextBox tb || tb.DataContext is not PlaylistViewModel vm)
        {
            return;
        }

        switch (e.Key)
        {
            case Key.Return or Key.Enter:
                vm.CommitRenameCommand.Execute(null);
                e.Handled = true;
                break;
            case Key.Escape:
                vm.CancelRenameCommand.Execute(null);
                e.Handled = true;
                break;
        }
    }

    // ReSharper disable once UnusedMember.Local
    private void PlaylistRenameTextBox_LostFocus(object? sender, RoutedEventArgs e)
    {
        if (sender is TextBox { DataContext: PlaylistViewModel vm } && vm.IsRenaming)
        {
            vm.CommitRenameCommand.Execute(null);
        }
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
            PlaylistInfoGrid.Bounds.Height +
            PlaylistInfoGrid.Margin.Top +
            PlaylistInfoGrid.Margin.Bottom;

        CalculatedHeight = CalculatedWidth + albumInfoHeight;
    }
}
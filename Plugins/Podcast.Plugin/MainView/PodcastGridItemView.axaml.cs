// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using ReactiveUI.Avalonia;

namespace Podcast.Plugin;

public partial class PodcastGridItemView : ReactiveUserControl<PodcastGridItemViewModel>
{
    public static readonly StyledProperty<double> CalculatedHeightProperty =
        AvaloniaProperty.Register<PodcastGridItemView, double>(nameof(CalculatedHeight), 100);

    public PodcastGridItemView()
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
        AlbumInfoGrid.SizeChanged += (_, _) => UpdateHeight(Bounds.Width);
        base.OnAttachedToVisualTree(e);
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        UpdateHeight(e.NewSize.Width);
    }

    private void UpdateHeight(double width)
    {
        if (width <= 0)
        {
            return;
        }

        CalculatedHeight = width + AlbumInfoGrid.Bounds.Height + AlbumInfoGrid.Margin.Top + AlbumInfoGrid.Margin.Bottom;
    }

    private void Button_OnClick(object? sender, RoutedEventArgs e)
    {
        AlbumContextMenu?.Open(sender as Control);
    }
}
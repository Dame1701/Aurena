// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using ReactiveUI.Avalonia;

namespace Aurena.Playlists;

public partial class PlaylistGridItemView : ReactiveUserControl<PlaylistViewModel>
{
    public static readonly StyledProperty<double> CalculatedHeightProperty =
        AvaloniaProperty.Register<PlaylistGridItemView, double>(nameof(CalculatedHeight), 100);

    public PlaylistGridItemView()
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
        PlaylistInfoGrid.SizeChanged += (_, _) => UpdateHeight(Bounds.Width);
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

        CalculatedHeight = width + PlaylistInfoGrid.Bounds.Height + PlaylistInfoGrid.Margin.Top +
                           PlaylistInfoGrid.Margin.Bottom;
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
}
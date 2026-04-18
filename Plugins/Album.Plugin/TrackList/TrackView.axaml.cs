// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.ComponentModel;
using System.Reactive.Disposables;
using System.Reactive.Linq;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.ReactiveUI;
using Avalonia.VisualTree;
using ReactiveUI;
using Serilog;

namespace Album.Plugin.TrackList;

public partial class TrackView : ReactiveUserControl<TrackViewModel>
{
    public TrackView()
    {
        InitializeComponent();

        this.WhenActivated(disposables =>
        {
            Observable
                .FromEventPattern<PointerPressedEventArgs>(
                    h => PointerPressed += h,
                    h => PointerPressed -= h)
                .SelectMany(e => Observable.FromAsync(() => HandlePointerPressedAsync(e.Sender, e.EventArgs)))
                .Subscribe(_ => { }, ex => Log.Logger.Warning(ex, "Drag-and-drop failed in TrackView"))
                .DisposeWith(disposables);
        });
    }

    private void OnContextMenuOpening(object? sender, CancelEventArgs e)
    {
        if (sender is not ContextMenu menu || DataContext is not TrackViewModel vm)
        {
            return;
        }

        menu.Items.Clear();
        foreach (var action in vm.ContextActions)
        {
            menu.Items.Add(new MenuItem { Header = action.Label, Command = action.Command });
        }

        if (menu.Items.Count == 0)
        {
            e.Cancel = true;
        }
    }

    private async Task HandlePointerPressedAsync(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(sender as Control).Properties.IsLeftButtonPressed)
        {
            return;
        }

        if (sender is UserControl userControl)
        {
            var parentListBox = userControl.FindAncestorOfType<ListBox>();

            if (parentListBox is null || userControl.DataContext is not TrackViewModel draggedItem)
            {
                return;
            }

#pragma warning disable CS0618
            var data = new DataObject();
            data.Set("Source", parentListBox);
            data.Set("AlbumTrack", draggedItem.Track);

            await DragDrop.DoDragDrop(e, data, DragDropEffects.Move);
#pragma warning restore CS0618
        }
    }
}
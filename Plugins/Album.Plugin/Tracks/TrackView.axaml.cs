// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.ComponentModel;
using System.Reactive.Disposables.Fluent;
using System.Reactive.Linq;
using Audora.UI.Input;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.VisualTree;
using ReactiveUI;
using ReactiveUI.Avalonia;
using Serilog;

namespace Album.Plugin.Tracks;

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

            var spinTransform = new RotateTransform(0);
            ScanningSpinner.RenderTransform = spinTransform;

            this.WhenAnyValue(x => x.ViewModel!.IsFingerprintScanning)
                .Select(scanning => scanning
                    ? Observable.Interval(TimeSpan.FromMilliseconds(16)).ObserveOn(AvaloniaScheduler.Instance)
                    : Observable.Never<long>())
                .Switch()
                .Subscribe(_ => spinTransform.Angle = (spinTransform.Angle + 6.0) % 360.0)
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

            var item = new DataTransferItem();
            item.Set(DragFormats.Source, parentListBox);
            item.Set(DragFormats.AlbumTrack, draggedItem.Track);
            var data = new DataTransfer();
            data.Add(item);

            await DragDrop.DoDragDropAsync(e, data, DragDropEffects.Move);
        }
    }
}
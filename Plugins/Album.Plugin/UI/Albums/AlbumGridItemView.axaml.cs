// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.ComponentModel;
using System.Reactive;
using System.Reactive.Disposables;
using Audora.UI.Common;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Platform.Storage;
using ReactiveUI;
using ReactiveUI.Avalonia;

namespace Album.Plugin.UI.Albums;

public partial class AlbumGridItemView : ReactiveUserControl<AlbumGridItemViewModel>
{
    public static readonly StyledProperty<double> CalculatedHeightProperty =
        AvaloniaProperty.Register<AlbumGridItemView, double>(nameof(CalculatedHeight), 100);

    private readonly List<object> _injectedContextMenuItems = [];
    private AlbumGridItemViewModel? _currentVm;
    private IDisposable? _interactions;

    public AlbumGridItemView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => RefreshVmBindings();
    }

    public double CalculatedHeight
    {
        get => GetValue(CalculatedHeightProperty);
        set => SetValue(CalculatedHeightProperty, value);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        RefreshVmBindings();
        PrecomputeHeight();
        base.OnAttachedToVisualTree(e);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        ClearVmBindings();
        base.OnDetachedFromVisualTree(e);
    }

    private void RefreshVmBindings()
    {
        ClearVmBindings();
        _currentVm = DataContext as AlbumGridItemViewModel;
        if (_currentVm is not { } vm)
        {
            return;
        }

        vm.ConfirmReplaceArtwork = () =>
            MessageDialog.ShowConfirmAsync(this, "Replace Artwork",
                "This album already has artwork. Do you want to replace it?");

        vm.ConfirmDeleteAlbum = () =>
            MessageDialog.ShowConfirmAsync(this, "Delete Album",
                $"Are you sure you want to delete \"{vm.Name}\"? This will permanently remove the album and its files from disk.");

        _interactions = vm.ImportArtworkInteraction.RegisterHandler(HandleImportArtwork);
    }

    private void ClearVmBindings()
    {
        _interactions?.Dispose();
        _interactions = null;

        if (_currentVm is not { } vm)
        {
            return;
        }

        vm.ConfirmReplaceArtwork = null;
        vm.ConfirmDeleteAlbum = null;
        _currentVm = null;
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        UpdateHeight(e.NewSize.Width);
    }

    private void PrecomputeHeight()
    {
        if (Parent is not ItemsRepeater repeater || repeater.Bounds.Width <= 0)
        {
            return;
        }

        if (repeater.Layout is not UniformGridLayout uniformGrid)
        {
            return;
        }

        var columnCount = Math.Max(1, (int)(repeater.Bounds.Width / uniformGrid.MinItemWidth));
        var slotWidth = repeater.Bounds.Width / columnCount;
        UpdateHeight(slotWidth - Margin.Left - Margin.Right);
    }

    private void UpdateHeight(double width)
    {
        if (width <= 0)
        {
            return;
        }

        CalculatedHeight = width;
    }

    private void OnAlbumContextMenuOpening(object? sender, CancelEventArgs e)
    {
        if (sender is not ContextMenu menu || DataContext is not AlbumGridItemViewModel vm)
        {
            return;
        }

        RefreshContextActions(menu, vm);
    }

    private void RefreshContextActions(ContextMenu menu, AlbumGridItemViewModel vm)
    {
        foreach (var item in _injectedContextMenuItems)
        {
            menu.Items.Remove(item);
        }

        _injectedContextMenuItems.Clear();

        var actions = vm.ContextActions;
        if (actions.Count == 0)
        {
            return;
        }

        // Insert before the final Separator+Delete pair (last 2 items).
        var insertAt = menu.Items.Count - 2;

        var sep = new Separator();
        menu.Items.Insert(insertAt++, sep);
        _injectedContextMenuItems.Add(sep);

        foreach (var action in actions)
        {
            var item = new MenuItem { Header = action.Label, Command = action.Command };
            if (action.IconKind is { } kind)
            {
                item.Icon = new AppIcon { Width = 16, Height = 16, Kind = kind };
            }

            menu.Items.Insert(insertAt++, item);
            _injectedContextMenuItems.Add(item);
        }
    }

    private async Task HandleImportArtwork(IInteractionContext<Unit, string?> context)
    {
        var topLevel = TopLevel.GetTopLevel(this);
        if (topLevel is null || DataContext is not AlbumGridItemViewModel vm)
        {
            context.SetOutput(null);
            return;
        }

        var poolRoot = await vm.GetMediaPoolRootAsync();
        var startFolder = !string.IsNullOrEmpty(poolRoot) && Directory.Exists(poolRoot)
            ? await topLevel.StorageProvider.TryGetFolderFromPathAsync(poolRoot)
            : null;

        var files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Import Album Artwork",
            AllowMultiple = false,
            SuggestedStartLocation = startFolder,
            FileTypeFilter =
            [
                new FilePickerFileType("Image Files")
                {
                    Patterns = ["*.jpg", "*.jpeg", "*.png", "*.webp", "*.bmp", "*.gif", "*.tiff"],
                    MimeTypes = ["image/*"]
                }
            ]
        });

        context.SetOutput(files.Count > 0 ? files[0].Path.LocalPath : null);
    }

    private void Button_OnClick(object? sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (AlbumContextMenu is not null && DataContext is AlbumGridItemViewModel vm)
        {
            RefreshContextActions(AlbumContextMenu, vm);
        }

        AlbumContextMenu?.Open(sender as Control);
    }
}
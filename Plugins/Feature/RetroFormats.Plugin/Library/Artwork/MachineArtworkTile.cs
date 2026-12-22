// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.Concurrent;
using Aurena.Core.Platforms;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace RetroFormats.Plugin.Library.Artwork;

// Renders a collection's machines as bundled artwork, tiled into a square (see MachineArtworkLayout for the
// per-count arrangement). Bound to the illustrated machines a collection spans; a machine with no artwork is
// expected to have been filtered out already, but is skipped defensively here too. Off the DataTemplate, so
// it rebuilds whenever Platforms changes.
internal sealed class MachineArtworkTile : Decorator
{
    public static readonly StyledProperty<IReadOnlyList<ComputerPlatform>?> PlatformsProperty =
        AvaloniaProperty.Register<MachineArtworkTile, IReadOnlyList<ComputerPlatform>?>(nameof(Platforms));

    // Bitmaps are immutable and small; decode each machine's PNG once and share it across every tile.
    private static readonly ConcurrentDictionary<ComputerPlatform, Bitmap?> BitmapCache = new();

    public IReadOnlyList<ComputerPlatform>? Platforms
    {
        get => GetValue(PlatformsProperty);
        set => SetValue(PlatformsProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == PlatformsProperty)
        {
            Rebuild();
        }
    }

    private void Rebuild()
    {
        var machines = (Platforms ?? [])
            .Where(MachineArtwork.HasArtwork)
            .ToList();

        if (machines.Count == 0)
        {
            Child = null;
            return;
        }

        var layout = MachineArtworkLayout.Compose(machines.Count);
        var grid = new Grid();
        for (var c = 0; c < layout.Columns; c++)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
        }

        for (var r = 0; r < layout.Rows; r++)
        {
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Star));
        }

        for (var i = 0; i < layout.MachineCells.Count; i++)
        {
            var bitmap = BitmapFor(machines[i]);
            if (bitmap is null)
            {
                continue;
            }

            // Uniform, not UniformToFill: scale the whole machine proportionally to fit its cell so nothing
            // is cropped. A cell that isn't square (the wide bottom cell for three machines) letterboxes
            // rather than cutting the image off.
            grid.Children.Add(PlaceCell(new Image
                {
                    Source = bitmap,
                    Stretch = Stretch.Uniform
                },
                layout.MachineCells[i]));
        }

        if (layout.OverflowCell is { } overflow)
        {
            grid.Children.Add(PlaceCell(BuildOverflowTile(layout.OverflowCount), overflow));
        }

        Child = grid;
    }

    private static Control PlaceCell(Control control, MachineArtworkCell cell)
    {
        Grid.SetColumn(control, cell.Column);
        Grid.SetRow(control, cell.Row);
        Grid.SetColumnSpan(control, cell.ColumnSpan);
        Grid.SetRowSpan(control, cell.RowSpan);
        return control;
    }

    // The "+N" tile for the machines beyond the four the grid can show.
    private static Control BuildOverflowTile(int count) => new Border
    {
        Background = new SolidColorBrush(Color.FromArgb(0x66, 0x20, 0x22, 0x28)),
        Child = new TextBlock
        {
            Text = $"+{count}",
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            FontWeight = FontWeight.SemiBold,
            Foreground = Brushes.White
        }
    };

    private static Bitmap? BitmapFor(ComputerPlatform platform) =>
        BitmapCache.GetOrAdd(platform, static p =>
        {
            if (MachineArtwork.AssetPathFor(p) is not { } path)
            {
                return null;
            }

            try
            {
                return new Bitmap(AssetLoader.Open(new Uri(path)));
            }
            catch (Exception)
            {
                // A missing/corrupt bundled asset must not crash the grid; fall through to the generic icon.
                return null;
            }
        });
}
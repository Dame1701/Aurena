// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;

namespace Aurena.UI.Common;

/// <summary>
///     A square-artwork collection tile shared by every media grid (albums, retro
///     modules, podcast subscriptions).  Renders a rounded, clipped artwork area above
///     a two-line caption (bold <see cref="Title" /> + subtle <see cref="Subtitle" />),
///     and raises <see cref="Command" /> when clicked.
/// </summary>
/// <remarks>
///     The artwork visual is supplied per-plugin via the <see cref="Artwork" /> slot
///     (an <c>ArtworkImage</c>, a placeholder icon, or any composition of them), and an
///     optional hover-revealed <see cref="Overlay" /> hosts a context-menu button.
///     Simple consumers set <see cref="Title" /> / <see cref="Subtitle" /> for the default
///     caption; consumers that need editable or otherwise bespoke caption content (e.g. an
///     inline rename field) supply the whole caption through the <see cref="Caption" /> slot,
///     which replaces the default two-line caption when set.
///     <para>
///         The tile measures its own slot inside the parent <see cref="ItemsRepeater" />
///         and drives <see cref="CalculatedHeight" /> so the artwork stays square as the
///         grid reflows — there is no per-plugin code-behind.
///     </para>
/// </remarks>
public class CollectionTile : TemplatedControl
{
    public static readonly StyledProperty<string?> TitleProperty =
        AvaloniaProperty.Register<CollectionTile, string?>(nameof(Title));

    public static readonly StyledProperty<string?> SubtitleProperty =
        AvaloniaProperty.Register<CollectionTile, string?>(nameof(Subtitle));

    public static readonly StyledProperty<ICommand?> CommandProperty =
        AvaloniaProperty.Register<CollectionTile, ICommand?>(nameof(Command));

    public static readonly StyledProperty<object?> ArtworkProperty =
        AvaloniaProperty.Register<CollectionTile, object?>(nameof(Artwork));

    public static readonly StyledProperty<object?> OverlayProperty =
        AvaloniaProperty.Register<CollectionTile, object?>(nameof(Overlay));

    public static readonly StyledProperty<object?> CaptionProperty =
        AvaloniaProperty.Register<CollectionTile, object?>(nameof(Caption));

    // Whether this tile's Artwork slot shows a real image. False (the default) keeps the translucent artwork
    // backing so an imageless tile still reads as a card; true drops it, so a semi-transparent
    // AurenaGridArtworkOpacity reveals the skin surface behind rather than a dark box.
    public static readonly StyledProperty<bool> HasArtworkProperty =
        AvaloniaProperty.Register<CollectionTile, bool>(nameof(HasArtwork));

    internal static readonly StyledProperty<double> CalculatedHeightProperty =
        AvaloniaProperty.Register<CollectionTile, double>(nameof(CalculatedHeight), 100);

    private IDisposable? _repeaterBoundsSubscription;

    public string? Title
    {
        get => GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    public string? Subtitle
    {
        get => GetValue(SubtitleProperty);
        set => SetValue(SubtitleProperty, value);
    }

    public ICommand? Command
    {
        get => GetValue(CommandProperty);
        set => SetValue(CommandProperty, value);
    }

    public object? Artwork
    {
        get => GetValue(ArtworkProperty);
        set => SetValue(ArtworkProperty, value);
    }

    public object? Overlay
    {
        get => GetValue(OverlayProperty);
        set => SetValue(OverlayProperty, value);
    }

    public object? Caption
    {
        get => GetValue(CaptionProperty);
        set => SetValue(CaptionProperty, value);
    }

    public bool HasArtwork
    {
        get => GetValue(HasArtworkProperty);
        set => SetValue(HasArtworkProperty, value);
    }

    internal double CalculatedHeight
    {
        get => GetValue(CalculatedHeightProperty);
        set => SetValue(CalculatedHeightProperty, value);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);

        if (Parent is ItemsRepeater repeater)
        {
            _repeaterBoundsSubscription = repeater
                .GetObservable(BoundsProperty)
                .Subscribe(_ => PrecomputeHeight());
        }
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _repeaterBoundsSubscription?.Dispose();
        _repeaterBoundsSubscription = null;
        base.OnDetachedFromVisualTree(e);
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
        var width = slotWidth - Margin.Left - Margin.Right;
        if (width > 0)
        {
            CalculatedHeight = width;
        }
    }
}
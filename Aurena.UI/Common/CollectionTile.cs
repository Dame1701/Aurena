// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using System.Windows.Input;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media.Transformation;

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
///     <para>
///         A window resize that changes the number of columns changes every tile's size and
///         position at once, which lands as a jump. The tile glides through that jump itself
///         (see <see cref="GridReflowGeometry" />), so every grid smooths its reflow without
///         its tab knowing anything about it.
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

    // How long a tile takes to glide from the slot it had before the grid reflowed into its new one.
    // Short on purpose: this is a settle, not a journey — a tile that changes row can cross the whole
    // grid, and a slow crossing reads as the contents being shuffled rather than the window resizing.
    private static readonly TimeSpan ReflowDuration = TimeSpan.FromMilliseconds(200);

    // The rect this tile was arranged in before the most recent arrange — the slot a reflow glides from.
    private Rect _previousSlot;

    // Columns the grid was last laid out in; 0 until the first layout, which must never glide.
    private int _columnCount;

    private IDisposable? _repeaterBoundsSubscription;

    public CollectionTile()
    {
        // The glide's transform is written in the grid's own coordinates — "draw yourself back over there,
        // that big" — which only holds with the origin at the tile's top-left. Avalonia's default centre
        // origin scales a tile about its middle, which would offset it by half of every size change.
        RenderTransformOrigin = RelativePoint.TopLeft;
    }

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
                .Subscribe(_ => OnGridArranged());
        }
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _repeaterBoundsSubscription?.Dispose();
        _repeaterBoundsSubscription = null;

        // Leave nothing behind for the repeater to recycle this tile with: a retained column count would
        // let its next item glide out of a slot it never occupied, and the transitions must go before the
        // transform they would otherwise animate away.
        _columnCount = 0;
        ClearValue(TransitionsProperty);
        ClearValue(RenderTransformProperty);

        base.OnDetachedFromVisualTree(e);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == BoundsProperty)
        {
            // Kept because a glide needs the slot the tile came *from*, and by the time the reflow is
            // noticed the tile is already in its new one: a panel arranges its children before its own
            // Bounds change is raised, so the repeater reports its new width only afterwards.
            _previousSlot = change.GetOldValue<Rect>();
        }
    }

    // The grid has been laid out: take the slot it gives this tile — which is what keeps the artwork
    // square — and, when the reflow was a change of column count, glide into it rather than appear in it.
    private void OnGridArranged()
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
        if (width <= 0)
        {
            return;
        }

        // A column count that has changed is the one resize that jumps: between two counts the slot simply
        // tracks the window, but crossing from one to the next resizes and repositions every tile at once.
        var reflowed = _columnCount != 0 && columnCount != _columnCount;
        _columnCount = columnCount;

        var artworkGrowth = width - CalculatedHeight;
        CalculatedHeight = width;

        if (reflowed)
        {
            GlideFromPreviousSlot(artworkGrowth);
        }
    }

    /// <summary>
    ///     Draws the tile back in the slot it occupied before the grid reflowed and lets a transition carry
    ///     it into the one it now has.
    /// </summary>
    /// <param name="artworkGrowth">
    ///     How much taller the artwork has just become. The tile is already in its new slot but still at its
    ///     old height — the <see cref="CalculatedHeight" /> set above only reaches the layout on the next
    ///     pass — so the rect it is gliding *to* is the arranged one grown by this. Waiting for the settled
    ///     rect instead would cost a frame, and that frame would paint the jump the glide exists to hide.
    /// </param>
    private void GlideFromPreviousSlot(double artworkGrowth)
    {
        var from = _previousSlot;
        var to = Bounds.WithHeight(Bounds.Height + artworkGrowth);
        if (from.Width <= 0 || from.Height <= 0 || to.Width <= 0 || to.Height <= 0)
        {
            // Nothing to glide from: this tile was realized into the reflow it is being told about.
            return;
        }

        // Put it back with no transition in play, then hand it one and release it — the animation is the
        // return to identity, which is the tile arriving where the layout has already placed it. Assigning
        // the transitions locally (rather than styling them on) is what makes the first of these two writes
        // instant, and lets the pair be torn down together when the tile is recycled.
        Transitions = null;
        RenderTransform = GridReflowGeometry.InverseOf(from, to);

        Transitions =
        [
            new TransformOperationsTransition
            {
                Property = RenderTransformProperty,
                Duration = ReflowDuration,
                Easing = new CubicEaseOut()
            }
        ];

        RenderTransform = TransformOperations.Identity;
    }
}

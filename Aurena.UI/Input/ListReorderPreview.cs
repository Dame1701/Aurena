// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Transformation;

namespace Aurena.UI.Input;

/// <summary>Where a drop would put the dragged row: beside <see cref="Item" />, on the given side.</summary>
public readonly record struct ListReorderTarget(object Item, bool InsertBefore);

/// <summary>
///     Live feedback while a row is dragged within a list: the dragged row fades back and slides into the
///     position it would land in, while the rows it passes slide the other way by exactly its height,
///     opening the space for it. The list animates into its post-drop layout with the pointer still down,
///     so the result is visible before committing to it.
///     <para>
///         Purely visual — every row keeps its place in the list and only carries a render transform, so an
///         abandoned drag leaves nothing behind and the drop is still the single move the view model makes.
///         Because the previewed layout is the layout the drop produces, clearing the transforms at the
///         moment of the move is invisible.
///     </para>
///     <para>
///         Knows nothing about what the rows are: drive it with the dragged item and the pointer position,
///         and it works for any reorderable <see cref="ListBox" /> (album tracks, playlist entries, queue
///         rows). Hence public — the callers are the feature plugins, as with <see cref="DragHelper" />.
///     </para>
/// </summary>
/// <param name="list">The list being reordered.</param>
/// <param name="canDrop">
///     Which items are positions in their own right. Rows that fail it (a group header, a separator) belong
///     to the group that follows them, so the pointer over one resolves to the next row that passes.
///     Null accepts every row.
/// </param>
public sealed class ListReorderPreview(ListBox list, Func<object?, bool>? canDrop = null)
{
    // Worn by every visible row for the life of a drag; the theme drops the hover/selection tint while it
    // is on. Carried by the rows rather than the list because a class put on an ancestor mid-drag does not
    // reliably restyle containers that were realized before it appeared.
    private const string ReorderingClass = "reordering";

    // How the row in hand is set apart from the rows it is moving among: faded back, and nudged up and to
    // the left out of the column the others keep. A row that has visibly stepped out of the line everything
    // else holds reads as picked up, where dimming alone can read as "disabled". The offset rides on top of
    // the row's gap travel, so the drag still tracks the pointer normally; it only ever shifts where the row
    // is drawn, never what a drop does.
    //
    // Translation only, deliberately — no scale. Scaling grows a row about its centre, so it overflows by
    // half the increase on *every* side, including the right, where a list's clip cuts it off and no inset
    // can reach. On a wide track row even 2% is ~9px a side. The rows carry a matching top-left margin (see
    // their views) for the offset here to move into; anything beyond that slack gets clipped.
    private const double DraggedOpacity = 0.6;
    private const double LiftOffsetX = -5;
    private const double LiftOffsetY = -5;
    private static readonly TimeSpan SlideDuration = TimeSpan.FromMilliseconds(160);

    // Held rather than captured so a view that hands over an unassigned x:Name field fails here, at
    // construction, instead of on the first drag long after the mistake.
    private readonly ListBox _list = list ?? throw new ArgumentNullException(nameof(list));

    // The offset each container is currently animating to. Doubles as the set to reset, so it reaches
    // containers that have since scrolled out of realization, and it stops an unchanged row being handed
    // the same offset again mid-animation (which would restart its transition and stutter).
    private readonly Dictionary<Control, double> _offsets = [];
    private Control? _dragged;
    private int _draggedIndex = -1;

    // The index the dragged row would be inserted *before*, in the list as it stands (so _draggedIndex
    // and _draggedIndex + 1 both mean "stays where it is").
    private int _gap = -1;

    /// <summary>Whether a drag is currently being previewed.</summary>
    public bool IsActive => _dragged is not null;

    /// <summary>
    ///     Shows the row bound to <paramref name="item" /> as picked up — the moment the pointer goes down on
    ///     its handle, before any drag session exists, so the press itself is acknowledged. Call
    ///     <see cref="End" /> if the press turns out to be an ordinary click that never moved.
    ///     <para>
    ///         Does nothing if its container is not realized (the row was scrolled out of view), or if a row
    ///         is already in hand.
    ///     </para>
    /// </summary>
    public void Lift(object item)
    {
        if (_dragged is not null)
        {
            return;
        }

        foreach (var container in _list.GetRealizedContainers())
        {
            if (!ReferenceEquals(container.DataContext, item))
            {
                continue;
            }

            _dragged = container;
            _draggedIndex = _list.IndexFromContainer(container);
            _gap = _draggedIndex;

            // Flatten every visible row for the duration: they slide past a still pointer, so their hover
            // tint lights up rows nobody is pointing at, and the row that was clicked to start the drag
            // would otherwise sit selected in the accent colour — competing with the tilt that is supposed
            // to be the one signal of what is being moved. Animate() tracks each row for the reset.
            foreach (var row in _list.GetRealizedContainers())
            {
                Animate(row);
                row.Classes.Add(ReorderingClass);
            }

            container.Opacity = DraggedOpacity;
            container.RenderTransform = Translation(0, true);
            return;
        }
    }

    /// <summary>
    ///     Takes up the drag of <paramref name="draggedItem" />. Normally the row is already in hand from
    ///     <see cref="Lift" /> on the press, in which case this leaves it exactly as it is rather than
    ///     restarting the look; a list that does not lift on press starts the preview here instead.
    /// </summary>
    public void Begin(object draggedItem)
    {
        if (_dragged is not null && ReferenceEquals(_dragged.DataContext, draggedItem))
        {
            return;
        }

        End();
        Lift(draggedItem);
    }

    /// <summary>
    ///     Moves the opening space to where the row would land if dropped at <paramref name="pointer" />
    ///     (in the list's coordinates), and reports that position. Null means the pointer resolved to
    ///     nowhere — above the first row or below the last — and the position already shown still stands.
    /// </summary>
    public ListReorderTarget? Update(Point pointer)
    {
        if (_dragged is null)
        {
            return null;
        }

        var rows = Rows();
        if (ListReorderGeometry.Resolve([.. rows.Select(row => row.Row)], pointer.Y, _gap) is not { } position)
        {
            return null;
        }

        if (position.Gap != _gap)
        {
            _gap = position.Gap;
            Apply(rows);
        }

        return _list.ContainerFromIndex(position.Index)?.DataContext is { } item
            ? new ListReorderTarget(item, position.InsertBefore)
            : null;
    }

    /// <summary>
    ///     Puts every row back. Call it from the drop, and from the end of the drag session (which arrives
    ///     however the drag finished) — but never from a drag-leave: the pointer tips outside the list at
    ///     its very edge, and tearing the preview down there makes the whole list spring back and rebuild
    ///     with every wobble along the boundary. A drag that wanders off the list simply keeps showing
    ///     where the row would land if it came back.
    ///     <para>
    ///     Instant, not animated: on a drop the rows are already drawn where the move
    ///     puts them, so the clear is invisible; on an abandoned drag the snap back reads as "not dropping
    ///     here". Safe to call when no drag is being previewed.
    ///     </para>
    /// </summary>
    public void End()
    {
        foreach (var container in _offsets.Keys)
        {
            container.Classes.Remove(ReorderingClass);
            container.ClearValue(Animatable.TransitionsProperty);
            container.ClearValue(Visual.RenderTransformProperty);
            container.ClearValue(Visual.OpacityProperty);
        }

        _offsets.Clear();
        _dragged = null;
        _draggedIndex = -1;
        _gap = -1;
    }

    // Parsed rather than built up operation by operation so the offsets read as the CSS-ish transform they
    // are; invariant, or a comma decimal separator would make the parse fail on a European machine.
    private static ITransform Translation(double y, bool lifted)
        => TransformOperations.Parse(lifted
            ? FormattableString.Invariant($"translate({LiftOffsetX}px, {y + LiftOffsetY}px)")
            : FormattableString.Invariant($"translateY({y}px)"));

    // The realized rows as the geometry sees them, by layout position. Layout, never where they are
    // currently drawn: the preview slides the rows, and mid-slide their drawn midpoints travel under a
    // still pointer — deciding from those flips the answer back and forth every frame.
    private List<(Control Container, ReorderRow Row)> Rows()
    {
        var rows = new List<(Control, ReorderRow)>();

        foreach (var container in _list.GetRealizedContainers())
        {
            var index = _list.IndexFromContainer(container);
            if (index < 0 || LayoutTop(container) is not { } top)
            {
                continue;
            }

            rows.Add((container, new ReorderRow(
                index, top, container.Bounds.Height, canDrop is null || canDrop(container.DataContext))));
        }

        return rows;
    }

    // The container's top edge in the list's coordinates, ignoring the render transforms this preview
    // applies: Bounds is the layout rect within the items panel, and the panel itself is never transformed.
    private double? LayoutTop(Control container)
        => container.Parent is Visual panel
            ? panel.TranslatePoint(new Point(0, container.Bounds.Y), _list)?.Y
            : null;

    private void Apply(List<(Control Container, ReorderRow Row)> rows)
    {
        if (_dragged is null)
        {
            return;
        }

        var gapHeight = _dragged.Bounds.Height;
        var draggedOffset = ListReorderGeometry.DraggedOffset([.. rows.Select(row => row.Row)], _draggedIndex, _gap);

        foreach (var (container, row) in rows)
        {
            if (!container.Classes.Contains(ReorderingClass))
            {
                container.Classes.Add(ReorderingClass);
            }

            SetOffset(container, ReferenceEquals(container, _dragged)
                ? draggedOffset
                : ListReorderGeometry.RowOffset(row.Index, _draggedIndex, _gap, gapHeight));
        }
    }

    private void SetOffset(Control container, double y)
    {
        if (_offsets.TryGetValue(container, out var current) && Math.Abs(current - y) < 0.5)
        {
            return;
        }

        Animate(container);
        _offsets[container] = y;
        container.RenderTransform = Translation(y, ReferenceEquals(container, _dragged));
    }

    // Local transitions, so the reset can ClearValue back to whatever the styles say rather than having
    // to remember and restore a previous value.
    private void Animate(Control container)
    {
        if (_offsets.ContainsKey(container))
        {
            return;
        }

        container.Transitions =
        [
            new TransformOperationsTransition
            {
                Property = Visual.RenderTransformProperty,
                Duration = SlideDuration,
                Easing = new CubicEaseOut()
            },
            new DoubleTransition
            {
                Property = Visual.OpacityProperty,
                Duration = SlideDuration
            }
        ];

        _offsets[container] = 0;
    }
}
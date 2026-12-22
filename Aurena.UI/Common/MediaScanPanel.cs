// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections;
using System.Collections.Specialized;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Threading;

namespace Aurena.UI.Common;

/// <summary>
///     The shared found-list panel for the scan tab: an error banner and the striped, virtualised
///     found-list (column header + rows), so the per-pool results UI is defined once. The per-source
///     "new / updated" tallies live in the pool's header band, and the scan-wide chrome — progress,
///     "scanned X / Y" and the start/cancel buttons — in the scan hub's footer, not here, because both
///     read the same on every pool tab.
/// </summary>
/// <remarks>
///     The host binds the per-pool state (<see cref="HasResults" />, <see cref="ResultsSource" /> …)
///     and supplies the bits that differ between media types: the column-header row
///     (<see cref="ResultsHeader" />) and the row <see cref="ItemTemplate" /> for
///     <see cref="ResultsSource" />. The found-list uses an
///     <c>ItemsControl</c> over a <c>VirtualizingStackPanel</c> inside a <c>ScrollViewer</c>, so it is
///     UI-virtualised — a scan that turns up tens of thousands of items only ever realises the rows in view.
/// </remarks>
public class MediaScanPanel : TemplatedControl
{
    public static readonly StyledProperty<string> ErrorMessageProperty =
        AvaloniaProperty.Register<MediaScanPanel, string>(nameof(ErrorMessage), string.Empty);

    public static readonly StyledProperty<bool> HasResultsProperty =
        AvaloniaProperty.Register<MediaScanPanel, bool>(nameof(HasResults));

    // On by default: the panel follows the scan, keeping the newest found row in view. The host binds this
    // to its "follow" toggle so the user can pin the list still and browse it without the stream yanking
    // their place back to the bottom.
    public static readonly StyledProperty<bool> AutoScrollProperty =
        AvaloniaProperty.Register<MediaScanPanel, bool>(nameof(AutoScroll), true);

    public static readonly StyledProperty<object?> ResultsHeaderProperty =
        AvaloniaProperty.Register<MediaScanPanel, object?>(nameof(ResultsHeader));

    public static readonly StyledProperty<IEnumerable?> ResultsSourceProperty =
        AvaloniaProperty.Register<MediaScanPanel, IEnumerable?>(nameof(ResultsSource));

    public static readonly StyledProperty<IDataTemplate?> ItemTemplateProperty =
        AvaloniaProperty.Register<MediaScanPanel, IDataTemplate?>(nameof(ItemTemplate));

    private ScrollViewer? _resultsScroller;

    public string ErrorMessage
    {
        get => GetValue(ErrorMessageProperty);
        set => SetValue(ErrorMessageProperty, value);
    }

    public bool HasResults
    {
        get => GetValue(HasResultsProperty);
        set => SetValue(HasResultsProperty, value);
    }

    public bool AutoScroll
    {
        get => GetValue(AutoScrollProperty);
        set => SetValue(AutoScrollProperty, value);
    }

    public object? ResultsHeader
    {
        get => GetValue(ResultsHeaderProperty);
        set => SetValue(ResultsHeaderProperty, value);
    }

    public IEnumerable? ResultsSource
    {
        get => GetValue(ResultsSourceProperty);
        set => SetValue(ResultsSourceProperty, value);
    }

    public IDataTemplate? ItemTemplate
    {
        get => GetValue(ItemTemplateProperty);
        set => SetValue(ItemTemplateProperty, value);
    }

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        _resultsScroller = e.NameScope.Find<ScrollViewer>("PART_ResultsScroller");
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        // Follow the scan: keep the most recently found item in view as rows stream in, so the user
        // always sees the latest discovery without scrolling. Owned here so every scanner gets it.
        if (change.Property == ResultsSourceProperty)
        {
            if (change.OldValue is INotifyCollectionChanged oldNotifier)
            {
                oldNotifier.CollectionChanged -= OnResultsChanged;
            }

            if (change.NewValue is INotifyCollectionChanged newNotifier)
            {
                newNotifier.CollectionChanged += OnResultsChanged;
            }
        }
    }

    private void OnResultsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        // Only follow while AutoScroll is on: with it off the user has pinned the list still to browse it,
        // so a freshly-found row must not yank their place back to the bottom.
        if (AutoScroll && e.Action == NotifyCollectionChangedAction.Add)
        {
            Dispatcher.UIThread.Post(() => _resultsScroller?.ScrollToEnd(), DispatcherPriority.Background);
        }
    }
}
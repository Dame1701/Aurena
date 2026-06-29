// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections;
using System.Collections.Specialized;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Threading;

namespace Aurena.UI.Common;

/// <summary>
///     The shared found-list panel for the scan tab: an error banner, the per-source tallies, and the
///     striped, virtualised found-list (column header + rows), so the per-pool results UI is defined
///     once. The scan-wide chrome — progress, "scanned X / Y" and the start/cancel buttons — lives in
///     the scan hub's footer, not here, because it reads the same on every pool tab.
/// </summary>
/// <remarks>
///     The host binds the per-pool state (<see cref="HasResults" />, <see cref="ResultsSource" /> …)
///     and supplies the bits that differ between media types: the per-source tallies
///     (<see cref="SummarySource" />), the column-header row (<see cref="ResultsHeader" />) and the row
///     <see cref="ItemTemplate" /> for <see cref="ResultsSource" />. The found-list uses an
///     <c>ItemsControl</c> over a <c>VirtualizingStackPanel</c> inside a <c>ScrollViewer</c>, so it is
///     UI-virtualised — a scan that turns up tens of thousands of items only ever realises the rows in view.
/// </remarks>
public class MediaScanPanel : TemplatedControl
{
    public static readonly StyledProperty<string> ErrorMessageProperty =
        AvaloniaProperty.Register<MediaScanPanel, string>(nameof(ErrorMessage), string.Empty);

    public static readonly StyledProperty<bool> HasResultsProperty =
        AvaloniaProperty.Register<MediaScanPanel, bool>(nameof(HasResults));

    public static readonly StyledProperty<object?> ResultsHeaderProperty =
        AvaloniaProperty.Register<MediaScanPanel, object?>(nameof(ResultsHeader));

    public static readonly StyledProperty<IEnumerable?> ResultsSourceProperty =
        AvaloniaProperty.Register<MediaScanPanel, IEnumerable?>(nameof(ResultsSource));

    public static readonly StyledProperty<IDataTemplate?> ItemTemplateProperty =
        AvaloniaProperty.Register<MediaScanPanel, IDataTemplate?>(nameof(ItemTemplate));

    public static readonly StyledProperty<IEnumerable?> SummarySourceProperty =
        AvaloniaProperty.Register<MediaScanPanel, IEnumerable?>(nameof(SummarySource));

    public static readonly StyledProperty<IDataTemplate?> SummaryItemTemplateProperty =
        AvaloniaProperty.Register<MediaScanPanel, IDataTemplate?>(nameof(SummaryItemTemplate));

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

    // The per-source tallies shown in the stats row (e.g. "Albums 12   Retro Collections 4"), rendered with
    // <see cref="SummaryItemTemplate" />. Generic so each scanner supplies its own summary shape and a
    // new scanning source appears automatically.
    public IEnumerable? SummarySource
    {
        get => GetValue(SummarySourceProperty);
        set => SetValue(SummarySourceProperty, value);
    }

    public IDataTemplate? SummaryItemTemplate
    {
        get => GetValue(SummaryItemTemplateProperty);
        set => SetValue(SummaryItemTemplateProperty, value);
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
        if (e.Action == NotifyCollectionChangedAction.Add)
        {
            Dispatcher.UIThread.Post(() => _resultsScroller?.ScrollToEnd(), DispatcherPriority.Background);
        }
    }
}
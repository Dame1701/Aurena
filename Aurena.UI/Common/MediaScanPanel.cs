// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections;
using System.Collections.Specialized;
using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Threading;

namespace Aurena.UI.Common;

/// <summary>
///     The shared media-library scan panel used by every scanner tab (albums, retro modules, …).
///     Owns the identical chrome — an error banner, a progress bar, the "scanned X / Y" and
///     found-count stats, and the start/cancel buttons (with a cancelling spinner) — plus the
///     striped, virtualised found-list, so the scan UI is defined once and can never drift apart.
/// </summary>
/// <remarks>
///     Each scanner binds its view-model state (<see cref="Total" />, <see cref="Processed" />,
///     <see cref="IsScanning" /> …) and supplies only the bits that genuinely differ between media
///     types: the per-source tallies (<see cref="SummarySource" />), the column-header row
///     (<see cref="ResultsHeader" />) and the row <see cref="ItemTemplate" /> for
///     <see cref="ResultsSource" />.  The found-list
///     uses an <c>ItemsRepeater</c> inside a <c>ScrollViewer</c>, so it is UI-virtualised — a scan
///     that turns up tens of thousands of items only ever realises the rows in view.
/// </remarks>
public class MediaScanPanel : TemplatedControl
{
    public static readonly StyledProperty<string> ErrorMessageProperty =
        AvaloniaProperty.Register<MediaScanPanel, string>(nameof(ErrorMessage), string.Empty);

    public static readonly StyledProperty<int> TotalProperty =
        AvaloniaProperty.Register<MediaScanPanel, int>(nameof(Total));

    public static readonly StyledProperty<int> ProcessedProperty =
        AvaloniaProperty.Register<MediaScanPanel, int>(nameof(Processed));

    public static readonly StyledProperty<bool> HasResultsProperty =
        AvaloniaProperty.Register<MediaScanPanel, bool>(nameof(HasResults));

    public static readonly StyledProperty<bool> IsScanningProperty =
        AvaloniaProperty.Register<MediaScanPanel, bool>(nameof(IsScanning));

    public static readonly StyledProperty<bool> IsCancellingProperty =
        AvaloniaProperty.Register<MediaScanPanel, bool>(nameof(IsCancelling));

    public static readonly StyledProperty<ICommand?> StartCommandProperty =
        AvaloniaProperty.Register<MediaScanPanel, ICommand?>(nameof(StartCommand));

    public static readonly StyledProperty<ICommand?> CancelCommandProperty =
        AvaloniaProperty.Register<MediaScanPanel, ICommand?>(nameof(CancelCommand));

    public static readonly StyledProperty<string> ScanTooltipProperty =
        AvaloniaProperty.Register<MediaScanPanel, string>(nameof(ScanTooltip), "Scan Media Library");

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

    public string ErrorMessage
    {
        get => GetValue(ErrorMessageProperty);
        set => SetValue(ErrorMessageProperty, value);
    }

    public int Total
    {
        get => GetValue(TotalProperty);
        set => SetValue(TotalProperty, value);
    }

    public int Processed
    {
        get => GetValue(ProcessedProperty);
        set => SetValue(ProcessedProperty, value);
    }

    public bool HasResults
    {
        get => GetValue(HasResultsProperty);
        set => SetValue(HasResultsProperty, value);
    }

    public bool IsScanning
    {
        get => GetValue(IsScanningProperty);
        set => SetValue(IsScanningProperty, value);
    }

    public bool IsCancelling
    {
        get => GetValue(IsCancellingProperty);
        set => SetValue(IsCancellingProperty, value);
    }

    public ICommand? StartCommand
    {
        get => GetValue(StartCommandProperty);
        set => SetValue(StartCommandProperty, value);
    }

    public ICommand? CancelCommand
    {
        get => GetValue(CancelCommandProperty);
        set => SetValue(CancelCommandProperty, value);
    }

    public string ScanTooltip
    {
        get => GetValue(ScanTooltipProperty);
        set => SetValue(ScanTooltipProperty, value);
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

    // The per-source tallies shown in the stats row (e.g. "Albums 12   Retro Tracks 4"), rendered with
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

    private ScrollViewer? _resultsScroller;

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

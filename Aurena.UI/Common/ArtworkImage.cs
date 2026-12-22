// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.TypedIds;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Automation.Peers;
using Avalonia.Media;
using Avalonia.Metadata;
using Avalonia.Threading;
using Serilog;

namespace Aurena.UI.Common;

public class ArtworkImage : Control, IDisposable
{
    public static readonly StyledProperty<AlbumIdAndService?> AlbumIdAndServiceProperty =
        AvaloniaProperty.Register<ArtworkImage, AlbumIdAndService?>(nameof(AlbumIdAndService));

    public static readonly StyledProperty<IImage?> SourceProperty =
        AvaloniaProperty.Register<ArtworkImage, IImage?>(nameof(Source));

    public static readonly StyledProperty<Stretch> StretchProperty =
        AvaloniaProperty.Register<ArtworkImage, Stretch>(nameof(Stretch), Stretch.Uniform);

    public static readonly StyledProperty<StretchDirection> StretchDirectionProperty =
        AvaloniaProperty.Register<ArtworkImage, StretchDirection>(
            nameof(StretchDirection),
            StretchDirection.Both);

    private readonly Transitions _fadeInTransitions = new()
    {
        new DoubleTransition
        {
            Property = OpacityProperty,
            Duration = TimeSpan.FromMilliseconds(200),
            Easing = new CubicEaseOut()
        }
    };

    private AlbumIdAndService? _heldAlbumIdAndService;

    private int _loadGeneration;

    static ArtworkImage()
    {
        AffectsRender<ArtworkImage>(SourceProperty, StretchProperty, StretchDirectionProperty);
        AffectsMeasure<ArtworkImage>(SourceProperty, StretchProperty, StretchDirectionProperty);
        AutomationProperties.ControlTypeOverrideProperty
            .OverrideDefaultValue<ArtworkImage>(AutomationControlType.Image);
    }

    public ArtworkImage()
    {
        PropertyChanged += OnPropertyChanged;
        Opacity = 0;
    }

    public AlbumIdAndService? AlbumIdAndService
    {
        get => GetValue(AlbumIdAndServiceProperty);
        set => SetValue(AlbumIdAndServiceProperty, value);
    }

    [Content]
    public IImage? Source
    {
        get => GetValue(SourceProperty);
        set => SetValue(SourceProperty, value);
    }

    public Stretch Stretch
    {
        get => GetValue(StretchProperty);
        set => SetValue(StretchProperty, value);
    }

    public StretchDirection StretchDirection
    {
        get => GetValue(StretchDirectionProperty);
        set => SetValue(StretchDirectionProperty, value);
    }

    protected override bool BypassFlowDirectionPolicies => true;

    public void Dispose()
    {
        Release();
        PropertyChanged -= OnPropertyChanged;
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        var current = AlbumIdAndService;
        if (Source is null && current is { } target && target.AlbumId != AlbumId.Empty)
        {
            StartLoadAsync(target);
        }
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        Release();
        base.OnDetachedFromVisualTree(e);
    }

    public override sealed void Render(DrawingContext context)
    {
        var source = Source;

        if (source != null && Bounds is { Width: > 0, Height: > 0 })
        {
            try
            {
                var viewPort = new Rect(Bounds.Size);
                var sourceSize = source.Size;

                var scale = Stretch.CalculateScaling(Bounds.Size, sourceSize, StretchDirection);
                var scaledSize = sourceSize * scale;
                var destRect = viewPort
                    .CenterRect(new Rect(scaledSize))
                    .Intersect(viewPort);
                var sourceRect = new Rect(sourceSize)
                    .CenterRect(new Rect(destRect.Size / scale));

                context.DrawImage(source, sourceRect, destRect);
            }
            catch
            {
                Dispatcher.UIThread.Post(() => Source = null);
            }
        }
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var source = Source;

        try
        {
            if (source != null)
            {
                return Stretch.CalculateSize(availableSize, source.Size, StretchDirection);
            }

            // No artwork — claim all finite available space so the surrounding border
            // renders at a consistent size rather than collapsing to zero.
            return new Size(
                double.IsInfinity(availableSize.Width) ? 0 : availableSize.Width,
                double.IsInfinity(availableSize.Height) ? 0 : availableSize.Height);
        }
        catch
        {
            Source = null;
            return new Size();
        }
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var source = Source;

        try
        {
            if (source != null)
            {
                return Stretch.CalculateSize(finalSize, source.Size);
            }

            return finalSize;
        }
        catch
        {
            Source = null;
            return new Size();
        }
    }

    protected override AutomationPeer OnCreateAutomationPeer()
        => new ImageAutomationPeer(this);

    private void OnPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property != AlbumIdAndServiceProperty)
        {
            return;
        }

        Release();

        if (e.NewValue is AlbumIdAndService newVal && newVal.AlbumId != AlbumId.Empty)
        {
            StartLoadAsync(newVal);
        }
    }

    private void StartLoadAsync(AlbumIdAndService target)
    {
        var generation = ++_loadGeneration;

        var cached = target.AlbumArtworkCacheService.TryGetCachedImage(target.AlbumId);
        if (cached != null)
        {
            _heldAlbumIdAndService = target;
            Source = cached;
            Opacity = 1;
            return;
        }

        Task.Run(() => target.AlbumArtworkCacheService.GetArtworkImage(target.AlbumId))
            .ContinueWith(t =>
            {
                if (t.IsFaulted)
                {
                    // A corrupt/missing image is already handled upstream (GetArtworkImage returns null),
                    // so a fault here is genuinely unexpected. Observe and log it rather than let it vanish
                    // as an unobserved-task exception.
                    Log.ForContext<ArtworkImage>()
                        .Error(t.Exception, "Failed to load album artwork for {AlbumId}", target.AlbumId);
                    return;
                }

                if (!t.IsCompletedSuccessfully)
                {
                    return; // cancelled — nothing to load or log
                }

                var image = t.Result;

                Dispatcher.UIThread.Post(() =>
                {
                    if (_loadGeneration != generation)
                    {
                        target.AlbumArtworkCacheService.ReleaseImage(target.AlbumId);
                        return;
                    }

                    _heldAlbumIdAndService = target;
                    Source = image;
                    if (image != null)
                    {
                        Transitions = _fadeInTransitions;
                        Opacity = 1;
                    }
                }, DispatcherPriority.Normal);
            }, TaskScheduler.Default);
    }

    private void Release()
    {
        _loadGeneration++;
        Transitions = null;
        Source = null;
        Opacity = 0;

        if (_heldAlbumIdAndService is { } held)
        {
            held.AlbumArtworkCacheService.ReleaseImage(held.AlbumId);
            _heldAlbumIdAndService = null;
        }
    }
}
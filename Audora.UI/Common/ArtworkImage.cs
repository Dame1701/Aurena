using Audora.Core.TypedIds;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Automation.Peers;
using Avalonia.Media;
using Avalonia.Metadata;

namespace Audora.UI.Common;

public class ArtworkImage : Control, IDisposable
{
    public static readonly StyledProperty<AlbumIdAndService> AlbumIdAndServiceProperty =
        AvaloniaProperty.Register<ArtworkImage, AlbumIdAndService>(nameof(AlbumIdAndService));

    public static readonly StyledProperty<IImage?> SourceProperty =
        AvaloniaProperty.Register<ArtworkImage, IImage?>(nameof(Source));

    public static readonly StyledProperty<Stretch> StretchProperty =
        AvaloniaProperty.Register<ArtworkImage, Stretch>(nameof(Stretch), Stretch.Uniform);

    public static readonly StyledProperty<StretchDirection> StretchDirectionProperty =
        AvaloniaProperty.Register<ArtworkImage, StretchDirection>(
            nameof(StretchDirection),
            StretchDirection.Both);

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
    }

    public AlbumIdAndService AlbumIdAndService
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
        PropertyChanged -= OnPropertyChanged;
    }

    public sealed override void Render(DrawingContext context)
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
                Source = null;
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
    {
        return new ImageAutomationPeer(this);
    }

    private void OnPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property != AlbumIdAndServiceProperty)
        {
            return;
        }

        if (e.NewValue is AlbumIdAndService newAlbumIdAndService)
        {
            if (newAlbumIdAndService.AlbumId != AlbumId.Empty)
            {
                Source = newAlbumIdAndService.AlbumArtworkCacheService.GetArtworkImage(newAlbumIdAndService.AlbumId);
            }
        }

        if (e.OldValue is AlbumIdAndService oldAlbumIdAndService)
        {
            if (oldAlbumIdAndService.AlbumId != AlbumId.Empty)
            {
                oldAlbumIdAndService.AlbumArtworkCacheService.ReleaseImage(oldAlbumIdAndService.AlbumId);
            }
        }
    }
}
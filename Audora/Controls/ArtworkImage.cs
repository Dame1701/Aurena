using System;
using Audora.Cache;
using Audora.Core.TypedIds;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Automation.Peers;
using Avalonia.Media;
using Avalonia.Metadata;

namespace Audora.Controls;

public class ArtworkImage : Control, IDisposable
{ 
    private static IAlbumArtworkCacheService? _albumArtworkCacheService;
    
    public static readonly StyledProperty<AlbumId> AlbumIdProperty =
        AvaloniaProperty.Register<ArtworkImage, AlbumId>(nameof(AlbumId));

    public static readonly StyledProperty<IAlbumArtworkCacheService> AlbumArtworkCacheProperty =
        AvaloniaProperty.Register<ArtworkImage, IAlbumArtworkCacheService>(nameof(AlbumArtworkCache));
    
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
        AutomationProperties.ControlTypeOverrideProperty.OverrideDefaultValue<ArtworkImage>(AutomationControlType.Image);
    }

    public ArtworkImage()
    {
        PropertyChanged += OnPropertyChanged;
    }
    
    public IAlbumArtworkCacheService AlbumArtworkCache
    {
        get => GetValue(AlbumArtworkCacheProperty);
        set => SetValue(AlbumArtworkCacheProperty, value);
    }

    public AlbumId AlbumId
    {
        get => GetValue(AlbumIdProperty);
        set => SetValue(AlbumIdProperty, value);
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

    public sealed override void Render(DrawingContext context)
    {
        var source = Source;

        if (source != null && Bounds is { Width: > 0, Height: > 0 })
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
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var source = Source;
        
        try
        {
            var result = new Size();

            if (source != null)
            {
                result = Stretch.CalculateSize(availableSize, source.Size, StretchDirection);
            }

            return result;
        }
        catch
        {
            return base.MeasureOverride(availableSize);
        }
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var source = Source;

        try
        {
            if (source != null)
            {
                var sourceSize = source.Size;
                var result = Stretch.CalculateSize(finalSize, sourceSize);
                return result;
            }
        }
        catch
        {
            return base.ArrangeOverride(finalSize);
        }
        
        return base.ArrangeOverride(finalSize);
    }

    protected override AutomationPeer OnCreateAutomationPeer()
    {
        return new ImageAutomationPeer(this);
    }
    
    private void OnPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == AlbumArtworkCacheProperty)
        {
            if (_albumArtworkCacheService is null)
            {
                if (e.NewValue is not null)
                {
                    _albumArtworkCacheService = (IAlbumArtworkCacheService)e.NewValue;
                }
            }
        }
        
        if (e.Property != AlbumIdProperty)
        {
            return;
        }

        if (e.NewValue is AlbumId newAlbumId)
        {
            if (newAlbumId != AlbumId.Empty)
            {
                Source = _albumArtworkCacheService?.GetArtworkImage(newAlbumId);
            }
        }
        
        if (e.OldValue is AlbumId oldAlbumId)
        {
            if (oldAlbumId != AlbumId.Empty)
            {
                _albumArtworkCacheService?.ReleaseImage(oldAlbumId);
            }
        }
    }
    
    public void Dispose()
    {
        PropertyChanged -= OnPropertyChanged;
    }
}
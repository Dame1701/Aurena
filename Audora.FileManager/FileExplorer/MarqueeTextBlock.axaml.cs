// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace Audora.FileManager.FileExplorer;

public partial class MarqueeTextBlock : UserControl
{
    public static readonly StyledProperty<string?> TextProperty =
        AvaloniaProperty.Register<MarqueeTextBlock, string?>(nameof(Text));

    private static int _openContextMenus;

    private readonly UnconstrainedPanel _panel;
    private readonly Stopwatch _sw = new();

    private readonly TextBlock _textBlock;
    private readonly TranslateTransform _transform = new();
    private double _animStart;
    private double _animTarget;
    private DispatcherTimer? _animTimer;
    private double _animTotalMs;
    private DispatcherTimer? _delayTimer;
    private bool _inScrollMode;

    public MarqueeTextBlock()
    {
        InitializeComponent();

        _textBlock = new TextBlock
        {
            TextWrapping = TextWrapping.NoWrap,
            TextTrimming = TextTrimming.CharacterEllipsis,
            RenderTransform = _transform,
            VerticalAlignment = VerticalAlignment.Center
        };

        _panel = new UnconstrainedPanel { ClipToBounds = true };
        _panel.Children.Add(_textBlock);
        Content = _panel;
    }

    public string? Text
    {
        get => GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    public static void OnContextMenuOpened()
    {
        _openContextMenus++;
    }

    public static void OnContextMenuClosed()
    {
        _openContextMenus = Math.Max(0, _openContextMenus - 1);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == TextProperty)
        {
            _textBlock.Text = change.GetNewValue<string?>();
        }
    }

    protected override void OnPointerEntered(PointerEventArgs e)
    {
        base.OnPointerEntered(e);
        if (_openContextMenus > 0)
        {
            return;
        }

        if (_inScrollMode)
        {
            // Returned while animating back — reverse immediately without delay
            StopAll();
            var ov = _textBlock.DesiredSize.Width - Bounds.Width;
            if (ov > 0)
            {
                StartAnimation(-ov);
            }

            return;
        }

        // Check natural text width without committing to scroll mode yet
        _textBlock.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        if (_textBlock.DesiredSize.Width - Bounds.Width <= 0)
        {
            return;
        }

        StopAll();
        _delayTimer = new DispatcherTimer(
            TimeSpan.FromMilliseconds(500),
            DispatcherPriority.Normal,
            (_, _) =>
            {
                _delayTimer?.Stop();
                _delayTimer = null;
                EnterScrollMode();
            });
        _delayTimer.Start();
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        StopAll();
        if (_inScrollMode)
        {
            StartAnimation(0);
        }
    }

    private void EnterScrollMode()
    {
        _inScrollMode = true;
        _textBlock.TextTrimming = TextTrimming.None;
        _panel.IsScrollMode = true;
        _panel.InvalidateMeasure();

        // Post after layout pass so DesiredSize reflects the unconstrained width
        Dispatcher.UIThread.Post(() =>
        {
            var overflow = _textBlock.DesiredSize.Width - Bounds.Width;
            if (overflow > 0)
            {
                StartAnimation(-overflow);
            }
        }, DispatcherPriority.Loaded);
    }

    private void RestoreEllipsis()
    {
        _inScrollMode = false;
        _transform.X = 0;
        _textBlock.TextTrimming = TextTrimming.CharacterEllipsis;
        _panel.IsScrollMode = false;
        _panel.InvalidateMeasure();
    }

    public void Stop()
    {
        StopAll();
        if (_inScrollMode)
        {
            RestoreEllipsis();
        }
    }

    private void StopAll()
    {
        _delayTimer?.Stop();
        _delayTimer = null;
        _animTimer?.Stop();
        _animTimer = null;
    }

    private void StartAnimation(double target)
    {
        var distance = Math.Abs(target - _transform.X);
        if (distance < 0.5)
        {
            _transform.X = target;
            if (target == 0 && _inScrollMode)
            {
                RestoreEllipsis();
            }

            return;
        }

        _animStart = _transform.X;
        _animTarget = target;
        _animTotalMs = distance / 60.0 * 1000;
        _sw.Restart();

        _animTimer = new DispatcherTimer(
            TimeSpan.FromMilliseconds(16),
            DispatcherPriority.Render,
            OnAnimTick);
        _animTimer.Start();
    }

    private void OnAnimTick(object? sender, EventArgs e)
    {
        if (_openContextMenus > 0)
        {
            _animTimer!.Stop();
            _animTimer = null;
            if (_inScrollMode)
            {
                RestoreEllipsis();
            }

            return;
        }

        var elapsed = _sw.Elapsed.TotalMilliseconds;
        if (elapsed >= _animTotalMs)
        {
            _transform.X = _animTarget;
            _animTimer!.Stop();
            _animTimer = null;
            if (_animTarget == 0 && _inScrollMode)
            {
                RestoreEllipsis();
            }

            return;
        }

        _transform.X = _animStart + (_animTarget - _animStart) * (elapsed / _animTotalMs);
    }

    // In normal mode: measures child at container width so TextTrimming kicks in.
    // In scroll mode: measures child at infinite width so the full TextLayout is built.
    private sealed class UnconstrainedPanel : Panel
    {
        public bool IsScrollMode { get; set; }

        protected override Size MeasureOverride(Size availableSize)
        {
            if (Children.Count == 0)
            {
                return default;
            }

            var child = Children[0];
            var w = IsScrollMode ? double.PositiveInfinity : availableSize.Width;
            child.Measure(new Size(w, availableSize.Height));
            return new Size(availableSize.Width, child.DesiredSize.Height);
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            if (Children.Count > 0)
            {
                var child = Children[0];
                var x = Math.Max(0.0, (finalSize.Width - child.DesiredSize.Width) / 2.0);
                child.Arrange(new Rect(new Point(x, 0), child.DesiredSize));
            }

            return finalSize;
        }
    }
}
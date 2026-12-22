// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Avalonia;
using Avalonia.Media;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using SkiaSharp;

namespace Aurena.Onboarding;

// A one-off custom draw operation that paints a captured snapshot through an SkSL "dissolve" shader over a
// target rect: each 8×8 cell is kept only while a per-cell hash exceeds Progress, so as Progress climbs 0→1
// the image erodes to nothing (drive Progress 1→0 to reverse it — pixels appearing from nothing). The rect is
// in the drawing layer's coordinate space, so the same full-canvas layer can erode the outgoing card at its
// position, then materialise the incoming card at (a possibly different) position.
internal sealed class DissolveDrawOperation : ICustomDrawOperation
{
    private const string ShaderSource =
        """
        uniform shader src;
        uniform float progress;
        uniform float2 origin;
        uniform float2 imgScale;
        uniform float blockSize;
        half4 main(float2 coord) {
            float2 local = coord - origin;
            half4 c = src.eval(local * imgScale);
            // One hash per blockSize×blockSize cell, so whole squares dissolve together rather than each pixel.
            float2 cell = floor(local / blockSize);
            float n = fract(sin(dot(cell, float2(12.9898, 78.233))) * 43758.5453);
            return progress < n ? c : half4(0.0);
        }
        """;

    // Compiled once — the SkSL is constant.
    private static SKRuntimeEffect? _effect;

    private readonly float _blockSize;
    private readonly SKImage _image;
    private readonly float _progress;
    private readonly float _scale;

    public DissolveDrawOperation(Rect rect, SKImage image, double progress, double scale, double blockSize)
    {
        Bounds = rect;
        _image = image;
        _progress = (float)progress;
        _scale = (float)scale;
        _blockSize = (float)blockSize;
    }

    public Rect Bounds { get; }

    public void Dispose()
    {
    }

    public bool Equals(ICustomDrawOperation? other) => false;

    public bool HitTest(Point p) => false;

    public void Render(ImmediateDrawingContext context)
    {
        if (context.TryGetFeature<ISkiaSharpApiLeaseFeature>() is not { } leaseFeature)
        {
            return;
        }

        using var lease = leaseFeature.Lease();

        _effect ??= SKRuntimeEffect.CreateShader(ShaderSource, out _);
        if (_effect is null)
        {
            return;
        }

        // Decal (not Clamp): sampling beyond the snapshot returns transparent rather than smearing the edge
        // pixels — otherwise, when the incoming card is larger than the captured one, the extra area shows a
        // solid band of the old edge colour during the dissolve. Nearest keeps the snapshot crisp (linear
        // filtering would blur it versus the sharp live card at the handoff).
        using var imageShader = _image.ToShader(
            SKShaderTileMode.Decal, SKShaderTileMode.Decal, new SKSamplingOptions(SKFilterMode.Nearest));
        var builder = new SKRuntimeShaderBuilder(_effect);
        builder.Uniforms["progress"] = _progress;
        builder.Uniforms["origin"] = new[]
        {
            (float)Bounds.X,
            (float)Bounds.Y
        };
        builder.Uniforms["imgScale"] = new[]
        {
            _scale,
            _scale
        };
        builder.Uniforms["blockSize"] = _blockSize;
        builder.Children["src"] = imageShader;

        using var shader = builder.Build();
        using var paint = new SKPaint
        {
            Shader = shader
        };
        lease.SkCanvas.DrawRect(
            new SKRect((float)Bounds.X, (float)Bounds.Y, (float)Bounds.Right, (float)Bounds.Bottom), paint);
    }
}
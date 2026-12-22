// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core;
using Aurena.UI.Icons;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using IconPacks.Avalonia.PhosphorIcons;

namespace RetroFormats.Plugin.Integrations.Library;

// Retro collections have no artwork on disk, so the Subsonic cover-art endpoint would 404 them (a broken
// image in the client). Instead we hand back the same glyph the desktop grid shows — the Phosphor "Cpu"
// icon — rendered once to a PNG and cached. One generic icon for every retro collection, matching the
// desktop, so it is rendered a single time and reused for all of them.
internal static class RetroCoverArt
{
    private const string FileName = "retro-cover.png";
    private static readonly Lock Gate = new();
    private static string? _path;

    // Path to the cached icon PNG, rendering it on first use. Null when rendering isn't possible (no live
    // render stack — e.g. a headless run), in which case the caller falls back to the endpoint's existing
    // 404 so nothing regresses.
    public static string? TryGetIconPath()
    {
        if (_path is { } cached && File.Exists(cached))
        {
            return cached;
        }

        lock (Gate)
        {
            if (_path is { } cached2 && File.Exists(cached2))
            {
                return cached2;
            }

            var target = Path.Combine(AurenaPaths.DataDirectory, FileName);
            if (!File.Exists(target) && !TryRender(target))
            {
                return null;
            }

            _path = target;
            return target;
        }
    }

    private static bool TryRender(string path)
    {
        try
        {
            // Rendering touches Avalonia's render stack, which is UI-thread bound; the request arrives on a
            // Kestrel thread, so marshal. Blocking is fine — it happens once, then every call hits the file.
            Dispatcher.UIThread.Invoke(() => Render(path));
            return File.Exists(path);
        }
        catch
        {
            // No live UI/render stack (headless/test): give up quietly and let the endpoint 404 as before.
            return false;
        }
    }

    private static void Render(string path)
    {
        var geometry = PhosphorIcons.Geometry(
            PhosphorIcons.WithWeight(PackIconPhosphorIconsKind.Cpu, PhosphorWeight.Regular));

        const int size = 256;
        var background = new SolidColorBrush(Color.FromRgb(0x2A, 0x2C, 0x33));
        var foreground = new SolidColorBrush(Color.FromRgb(0xB4, 0xB8, 0xC4));

        var bitmap = new RenderTargetBitmap(new PixelSize(size, size), new Vector(96, 96));
        using (var ctx = bitmap.CreateDrawingContext())
        {
            ctx.FillRectangle(background, new Rect(0, 0, size, size));

            // The glyph's coordinates live in the Phosphor design canvas; scale it to ~62% of the tile and
            // centre it, so it reads as a clear icon rather than filling edge to edge.
            const double coverage = 0.62;
            var factor = coverage * size / PhosphorIcons.DesignCanvas;
            var offset = size * (1 - coverage) / 2;
            using (ctx.PushTransform(
                       Matrix.CreateScale(factor, factor) * Matrix.CreateTranslation(offset, offset)))
            {
                ctx.DrawGeometry(foreground, null, geometry);
            }
        }

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var stream = File.Create(path);
        bitmap.Save(stream, PngBitmapEncoderOptions.Default);
    }
}
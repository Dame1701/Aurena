// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Aurena.Core;
using Avalonia;
using Avalonia.Controls;

namespace Aurena;

// Remembers each top-level window's on-screen geometry between runs in a small JSON file alongside the
// database, so the main and mini windows reopen where the user left them. Position is stored in physical
// pixels (matching Window.Position); size in device-independent units (matching Window.Width/Height).
internal static class WindowStatePersistence
{
    private static readonly string FilePath = Path.Combine(AurenaPaths.DataDirectory, "window-state.json");
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private static readonly object Gate = new();

    // Restores the saved geometry (if any) before the window is shown, and saves it again when the window
    // closes. includeHeight is false for a window whose height is content-driven (SizeToContent), where a
    // stored height would fight the auto-size.
    public static void Apply(Window window, string key, bool includeHeight)
    {
        if (TryLoad(key, out var state))
        {
            window.WindowStartupLocation = WindowStartupLocation.Manual;
            window.Position = new PixelPoint(state.X, state.Y);
            if (state.Width > 0)
            {
                window.Width = state.Width;
            }

            if (includeHeight && state.Height > 0)
            {
                window.Height = state.Height;
            }

            // Screens are only known once the window is up; pull it back into view if the saved spot is now
            // off-screen (e.g. a monitor was unplugged or the layout changed).
            window.Opened += (_, _) => EnsureOnScreen(window);
        }

        window.Closing += (_, _) => Save(window, key, includeHeight);
    }

    private static void EnsureOnScreen(Window window)
    {
        var screens = window.Screens;
        if (screens is null || screens.All.Count == 0)
        {
            return;
        }

        var size = PixelSize.FromSize(window.Bounds.Size, window.RenderScaling);
        var frame = new PixelRect(window.Position, size);
        if (screens.All.Any(s => s.Bounds.Intersects(frame)))
        {
            return;
        }

        var target = screens.Primary ?? screens.All[0];
        var area = target.WorkingArea;
        window.Position = new PixelPoint(
            area.X + System.Math.Max(0, (area.Width - size.Width) / 2),
            area.Y + System.Math.Max(0, (area.Height - size.Height) / 2));
    }

    private static void Save(Window window, string key, bool includeHeight)
    {
        // Only persist a normal frame — restoring a maximised, minimised or fullscreen geometry as a plain
        // window would look wrong.
        if (window.WindowState != WindowState.Normal)
        {
            return;
        }

        var state = new WindowBounds
        {
            X = window.Position.X,
            Y = window.Position.Y,
            Width = SafeSize(window.Width, window.Bounds.Width),
            Height = includeHeight ? SafeSize(window.Height, window.Bounds.Height) : 0
        };

        lock (Gate)
        {
            var all = LoadAll();
            all[key] = state;
            try
            {
                Directory.CreateDirectory(AurenaPaths.DataDirectory);
                File.WriteAllText(FilePath, JsonSerializer.Serialize(all, JsonOptions));
            }
            catch
            {
                // Window geometry is a convenience; never let a failed write break shutdown.
            }
        }
    }

    private static bool TryLoad(string key, out WindowBounds state)
    {
        lock (Gate)
        {
            var found = LoadAll().GetValueOrDefault(key);
            state = found ?? new WindowBounds();
            return found is not null;
        }
    }

    private static Dictionary<string, WindowBounds> LoadAll()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                return JsonSerializer.Deserialize<Dictionary<string, WindowBounds>>(File.ReadAllText(FilePath))
                       ?? [];
            }
        }
        catch
        {
            // Corrupt/unreadable file: start fresh rather than fail.
        }

        return [];
    }

    // A resizable window keeps its size in Width/Height; a SizeToContent one reports NaN there, so fall back
    // to the measured bounds.
    private static double SafeSize(double preferred, double fallback) =>
        double.IsNaN(preferred) || preferred <= 0 ? fallback : preferred;

    private sealed class WindowBounds
    {
        public int X { get; set; }
        public int Y { get; set; }
        public double Width { get; set; }
        public double Height { get; set; }
    }
}

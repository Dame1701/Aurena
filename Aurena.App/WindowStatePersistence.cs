// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Text.Json;
using Aurena.Core;
using Avalonia;
using Avalonia.Controls;

namespace Aurena;

// Remembers the window's on-screen geometry — and whether it was left in mini mode — between runs in a small
// JSON file alongside the database, so it reopens where and how the user left it. Position is stored in physical
// pixels (matching Window.Position); size in device-independent units (matching Window.Width/Height).
internal static class WindowStatePersistence
{
    private static readonly string FilePath = Path.Combine(AurenaPaths.DataDirectory, "window-state.json");
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };
    private static readonly Lock Gate = new();

    // Restores the saved geometry (if any) before the window is shown, and saves it again when the window
    // closes. includeHeight is false for a window whose height is content-driven (SizeToContent), where a
    // stored height would fight the auto-size. isMini/fullSize let a window that can be compact persist the flag
    // and the full (not compact) geometry; the return value is whether it was last closed in mini mode.
    public static bool Apply(
        Window window,
        string key,
        bool includeHeight,
        Func<bool>? isMini = null,
        Func<(double Width, double Height)>? fullSize = null)
    {
        var wasMini = false;
        if (TryLoad(key, out var state))
        {
            wasMini = state.Mini;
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

        window.Closing += (_, _) => Save(window, key, includeHeight, isMini, fullSize);
        return wasMini;
    }

    private static void EnsureOnScreen(Window window)
    {
        var screens = window.Screens;
        if (screens is null || screens.All.Count == 0)
        {
            return;
        }

        // DesktopScaling, because this size is about to be combined with Position and compared against
        // Screen bounds, all of which are desktop coordinates. RenderScaling would make the frame twice
        // its real size on a Retina Mac and mis-place the rescue centring below. See WindowGeometry.
        var size = WindowGeometry.ToDesktopSize(window.Bounds.Size, window.DesktopScaling);
        var frame = new PixelRect(window.Position, size);
        if (screens.All.Any(s => s.Bounds.Intersects(frame)))
        {
            return;
        }

        var target = screens.Primary ?? screens.All[0];
        var area = target.WorkingArea;
        window.Position = new PixelPoint(
            area.X + Math.Max(0, (area.Width - size.Width) / 2),
            area.Y + Math.Max(0, (area.Height - size.Height) / 2));
    }

    private static void Save(
        Window window,
        string key,
        bool includeHeight,
        Func<bool>? isMini,
        Func<(double Width, double Height)>? fullSize)
    {
        // Only persist a normal frame — restoring a maximised, minimised or fullscreen geometry as a plain
        // window would look wrong.
        if (window.WindowState != WindowState.Normal)
        {
            return;
        }

        var mini = isMini?.Invoke() ?? false;

        // In mini mode the live window is compact; persist the remembered full geometry so the next launch
        // restores the real window size (and then re-enters mini, per the flag).
        double width;
        double height;
        if (mini && fullSize is not null)
        {
            (width, height) = fullSize();
        }
        else
        {
            width = SafeSize(window.Width, window.Bounds.Width);
            height = includeHeight ? SafeSize(window.Height, window.Bounds.Height) : 0;
        }

        var state = new WindowBounds
        {
            X = window.Position.X,
            Y = window.Position.Y,
            Width = width,
            Height = height,
            Mini = mini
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
        public bool Mini { get; set; }
    }
}
// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Avalonia.Input;
using Serilog;

namespace Aurena.UI.Input;

/// <summary>
///     Starts a move drag-drop session and logs any fault rather than letting it fault the pointer handler.
///     Shared by the track-row views across the feature plugins (album, playlist, retro), which all begin an
///     identical drag — hence public: the callers live in other assemblies, not in Aurena.UI.
/// </summary>
public static class DragHelper
{
    public static async Task StartAsync(PointerPressedEventArgs args, DataTransfer data, string source)
    {
        try
        {
            await DragDrop.DoDragDropAsync(args, data, DragDropEffects.Move);
        }
        catch (Exception ex)
        {
            Log.Logger.Warning(ex, "Drag-and-drop failed in {Source}", source);
        }
    }
}
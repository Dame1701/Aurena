// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace RemoteWeb.Plugin;

// Tracks the current shell-mode id so the SSE connection snapshot can report it to newly connected web
// clients. Updated from ShellModeChangedEvent; "player" is the standard shell. Replaces the old reliance
// on RemoteWebSettings.Mode, keeping app-mode state out of the remote-server settings.
internal sealed class RemoteWebShellState
{
    public string CurrentModeId { get; set; } = "player";
}

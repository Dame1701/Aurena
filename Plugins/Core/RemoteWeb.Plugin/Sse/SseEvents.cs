// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace RemoteWeb.Plugin.Sse;

internal static class SseEvents
{
    public const string AppModeChanged = "app-mode-changed";
    public const string PlaybackStateChanged = "playback-state-changed";
    public const string TrackChanged = "track-changed";
    public const string PositionChanged = "position-changed";
    public const string VolumeChanged = "volume-changed";
    public const string CollectionBrowsed = "collection-browsed";
    public const string ThemeChanged = "theme-changed";
}
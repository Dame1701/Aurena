// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Albums.Plugin.Engine;

// Where a track's FilePath points and whether it can be opened: the one place the engine and its provider decide
// what an http(s) URL and a file are.
internal readonly record struct PlaybackUri(string Uri, bool IsPlayable)
{
    public bool IsStreamed => !Uri.StartsWith("file:", StringComparison.Ordinal);

    // Local tracks must exist on disk; streamed tracks (e.g. podcast enclosures) carry an http(s) URL that
    // playbin opens directly, so those are not gated on File.Exists.
    public static PlaybackUri Resolve(string filePath)
    {
        if (System.Uri.TryCreate(filePath, UriKind.Absolute, out var absolute) && absolute.Scheme is "http" or "https")
        {
            return new PlaybackUri(absolute.AbsoluteUri, true);
        }

        var uri = absolute is { Scheme: "file" } ? absolute : new Uri(Path.GetFullPath(filePath));
        return new PlaybackUri(uri.AbsoluteUri, File.Exists(filePath));
    }
}

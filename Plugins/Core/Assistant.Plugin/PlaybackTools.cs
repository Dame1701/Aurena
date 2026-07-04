// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.ComponentModel;
using Aurena.Core;
using Aurena.Core.Abstractions;
using ModelContextProtocol.Server;

namespace Assistant.Plugin;

// The MCP tool surface. Step 1 is deliberately one read-only tool so we can prove the MCP layer in
// isolation (Inspector / Claude Code, no LLM). [Description] text is what the model reads to decide
// when to call a tool, so it is written for a reader, not as an API doc. The method is static; its
// IAudioPlayService argument is injected by the SDK from the request's DI container.
[McpServerToolType]
internal sealed class PlaybackTools
{
    [McpServerTool(Name = "get_now_playing")]
    [Description("Returns what Aurena is currently playing: the track name, artist, source and player state.")]
    public static string GetNowPlaying(IAudioPlayService audioService)
    {
        var track = audioService.GetTrackFromIndex(audioService.PlayingTrackIndex);
        if (track is null)
        {
            return "Nothing is playing.";
        }

        var state = audioService.State.ToString().ToLowerInvariant();
        var source = audioService.PlayingTrackCollection?.Name;
        var artist = (audioService.PlayingTrackCollection as IAttributedCollection)?.Artist;

        return string.IsNullOrWhiteSpace(artist)
            ? $"{state}: \"{track.Name}\" from \"{source}\"."
            : $"{state}: \"{track.Name}\" by {artist} from \"{source}\".";
    }

    // Transport commands. No guards here on purpose: "nothing is playing" and "already at the end" are
    // invariants the audio engine owns for every client, so these tools just forward the intent and
    // report it. The engine no-ops safely when there is nothing to act on.
    [McpServerTool(Name = "pause")]
    [Description("Pauses playback.")]
    public static string Pause(IAudioPlayService audioService)
    {
        audioService.Pause();
        return "Paused.";
    }

    [McpServerTool(Name = "resume")]
    [Description("Resumes playback after a pause.")]
    public static string Resume(IAudioPlayService audioService)
    {
        audioService.Play();
        return "Resumed.";
    }

    [McpServerTool(Name = "next")]
    [Description("Skips to the next track.")]
    public static string Next(IAudioPlayService audioService)
    {
        audioService.SkipNextTrack();
        return "Skipped to the next track.";
    }

    [McpServerTool(Name = "previous")]
    [Description("Skips to the previous track.")]
    public static string Previous(IAudioPlayService audioService)
    {
        audioService.SkipPreviousTrack();
        return "Skipped to the previous track.";
    }
}

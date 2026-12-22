// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.ComponentModel;
using Aurena.Core;
using Aurena.Core.Abstractions;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using ModelContextProtocol.Server;

namespace Assistant.Plugin;

// The MCP tool surface. Step 1 is deliberately one read-only tool so we can prove the MCP layer in
// isolation (Inspector / Claude Code, no LLM). [Description] text is what the model reads to decide
// when to call a tool, so it is written for a reader, not as an API doc. The method is static; its
// IAudioPlayService argument is injected by the SDK from the request's DI container.
[McpServerToolType]
internal sealed class PlaybackTools
{

    // Volume. Intent-shaped rather than making the model do arithmetic: relative up/down tools own the
    // step size, and set_volume takes a human percent. None of these clamp — the audio engine owns the
    // 0–1 invariant for every client, so an out-of-range value from the model is caught there, not here.
    // Each change is announced with VolumeChangedEvent, the same way the UI and Remote Web do it, so the
    // desktop volume slider and any connected remote client follow the assistant live.
    private const float VolumeStep = 0.1f;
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

    [McpServerTool(Name = "set_volume")]
    [Description("Sets the volume to an absolute level as a percentage from 0 to 100.")]
    public static string SetVolume(
        [Description("Volume percentage, 0-100.")] double percent,
        IAudioPlayService audioService,
        IMemoryMessageBus bus)
    {
        audioService.Volume = (float)(percent / 100.0);
        return $"Volume set to {Announce(audioService, bus)}%.";
    }

    [McpServerTool(Name = "increase_volume")]
    [Description("Turns the volume up a step.")]
    public static string IncreaseVolume(IAudioPlayService audioService, IMemoryMessageBus bus)
    {
        audioService.Volume += VolumeStep;
        return $"Volume increased to {Announce(audioService, bus)}%.";
    }

    [McpServerTool(Name = "decrease_volume")]
    [Description("Turns the volume down a step.")]
    public static string DecreaseVolume(IAudioPlayService audioService, IMemoryMessageBus bus)
    {
        audioService.Volume -= VolumeStep;
        return $"Volume decreased to {Announce(audioService, bus)}%.";
    }

    [McpServerTool(Name = "mute")]
    [Description("Mutes the audio.")]
    public static string Mute(IAudioPlayService audioService, IMemoryMessageBus bus)
    {
        audioService.IsMuted = true;
        Announce(audioService, bus);
        return "Muted.";
    }

    [McpServerTool(Name = "unmute")]
    [Description("Unmutes the audio.")]
    public static string Unmute(IAudioPlayService audioService, IMemoryMessageBus bus)
    {
        audioService.IsMuted = false;
        Announce(audioService, bus);
        return "Unmuted.";
    }

    // Publishes the volume-changed fact and returns the resulting level as a percentage for the reply.
    // Volume is read back after the set so the reported figure reflects the engine's clamp.
    private static int Announce(IAudioPlayService audioService, IMemoryMessageBus bus)
    {
        // The source rides along: under bit-perfect output the level being reported is the device's, and
        // persisting it as Aurena's own would hand the user a level that was never theirs on next launch.
        bus.Publish(new VolumeChangedEvent(
            audioService.Volume, audioService.IsMuted, audioService.VolumeSource));
        return (int)Math.Round(audioService.Volume * 100);
    }
}
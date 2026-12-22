// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Data.Repository;
using Aurena.Audio.GStreamer;
using Aurena.Audio.GStreamer.Native;
using Aurena.Core.TypedIds;
using Aurena.Infrastructure.Data;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Albums.Plugin.Tools.DurationFix;

internal sealed record DurationFixProgress(int Current, int Total, string TrackName);

internal sealed record DurationFixResult(int Fixed, int Unchanged, int Failed);

internal interface IDurationFixService
{
    Task<DurationFixResult> FixAsync(
        IReadOnlyList<(TrackId Id, string AbsolutePath, TimeSpan StoredDuration, string Name)> tracks,
        IProgress<DurationFixProgress> progress,
        CancellationToken ct);
}

internal sealed class DurationFixService(
    IServiceScopeFactory scopeFactory,
    ILogger<DurationFixService> logger) : IDurationFixService
{
    private static readonly TimeSpan ChangedThreshold = TimeSpan.FromSeconds(1);

    public async Task<DurationFixResult> FixAsync(
        IReadOnlyList<(TrackId Id, string AbsolutePath, TimeSpan StoredDuration, string Name)> tracks,
        IProgress<DurationFixProgress> progress,
        CancellationToken ct)
    {
        int fixed_ = 0, unchanged = 0, failed = 0;

        // One scope for the whole run; each fix is still committed individually so a cancel
        // mid-run keeps every duration corrected so far.
        using var scope = scopeFactory.CreateScope();
        var repo = scope.ServiceProvider.GetRequiredService<IAlbumWriter>();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork<AlbumContext>>();

        for (var i = 0; i < tracks.Count; i++)
        {
            if (ct.IsCancellationRequested)
            {
                break;
            }

            var (id, path, stored, name) = tracks[i];
            progress.Report(new DurationFixProgress(i + 1, tracks.Count, name));

            TimeSpan? probed;
            try
            {
                probed = await Task.Run(() => ProbeFileDuration(path, ct), ct);
            }
            catch (OperationCanceledException)
            {
                break;
            }

            // A cancelled probe also returns null; stopping early is not a failed track.
            if (ct.IsCancellationRequested)
            {
                break;
            }

            if (probed is null)
            {
                logger.LogWarning("Duration probe failed for {Path}", path);
                failed++;
                continue;
            }

            if (Math.Abs((probed.Value - stored).TotalSeconds) < ChangedThreshold.TotalSeconds)
            {
                unchanged++;
                continue;
            }

            try
            {
                await repo.UpdateTrackDurationAsync(id, probed.Value);
                await unitOfWork.SaveChangesAsync(ct);
                fixed_++;
                logger.LogInformation("Fixed duration for {Name}: {Old} → {New}",
                    name, stored, probed.Value);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Failed to update duration for {Name}", name);
                failed++;
            }
        }

        return new DurationFixResult(fixed_, unchanged, failed);
    }

    private TimeSpan? ProbeFileDuration(string filePath, CancellationToken ct)
    {
        var element = GstElement.Make("playbin");
        if (element is null)
        {
            logger.LogWarning("GStreamer: playbin element could not be created for {Path}", filePath);
            return null;
        }

        using var playbin = GstPipeline.Own(element);

        try
        {
            // fakesink with sync=false: decode as fast as possible without touching the
            // audio device, so the probe never contends with the main playback engine.
            using (var fakeSink = GstElement.Make("fakesink"))
            {
                if (fakeSink is not null)
                {
                    fakeSink["sync"] = false;
                    playbin["audio-sink"] = fakeSink;
                }
            }

            playbin.SetText("uri", new Uri(Path.GetFullPath(filePath)).AbsoluteUri);
            playbin.SetState(GstState.Playing);

            // Poll the bus until EOS, error, or cancellation.
            while (!ct.IsCancellationRequested)
            {
                using var msg = playbin.Bus.TimedPop(TimeSpan.FromSeconds(0.5), GstMessageType.Eos | GstMessageType.Error);
                if (msg is null)
                {
                    continue;
                }

                if (msg.Type == GstMessageType.Eos)
                {
                    break;
                }

                var error = msg.ParseError(out var debug);
                logger.LogWarning("GStreamer error probing {Path}: {Error} [{Debug}]",
                    filePath, error, debug);
                return null;
            }

            if (ct.IsCancellationRequested)
            {
                return null;
            }

            // Position at EOS = true decoded length.
            if (playbin.QueryPosition() is > 0 and var position)
            {
                return TimeSpan.FromSeconds(position / (double)GstClock.Second);
            }

            // Some formats only populate duration after a full decode pass.
            if (playbin.QueryDuration() is > 0 and var duration)
            {
                return TimeSpan.FromSeconds(duration / (double)GstClock.Second);
            }

            logger.LogWarning("Could not determine duration after full decode for {Path}", filePath);
            return null;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "GStreamer probe threw for {Path}", filePath);
            return null;
        }
    }
}

// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Aurena.Core.MediaLibrary;
using Aurena.Core.Streaming;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using static Subsonic.Plugin.SubsonicFormat;

namespace Subsonic.Plugin;

// Binary delivery: streaming/downloading a track file and serving cover art. These bypass the JSON
// envelope and write the file directly.
internal static class SubsonicMediaEndpoints
{
    public static void Map(WebApplication app)
    {
        SubsonicEndpoints.MapTwin(app, "stream", StreamAsync);
        // download always serves the original bytes — only stream transcodes.
        SubsonicEndpoints.MapTwin(app, "download", DownloadAsync);
        SubsonicEndpoints.MapTwin(app, "getCoverArt", GetCoverArtAsync);
    }

    private static async Task StreamAsync(HttpContext ctx)
    {
        var song = await ResolveSongAsync(ctx);
        if (song is null)
        {
            return;
        }

        if (await TryTranscodeAsync(ctx, song))
        {
            return;
        }

        await SendFileAsync(ctx, song.FilePath, ContentTypeFor(Path.GetExtension(song.FilePath)));
    }

    private static async Task DownloadAsync(HttpContext ctx)
    {
        var song = await ResolveSongAsync(ctx);
        if (song is null)
        {
            return;
        }

        await SendFileAsync(ctx, song.FilePath, ContentTypeFor(Path.GetExtension(song.FilePath)));
    }

    // Transcodes the track into the configured streaming profile when one is set and the source isn't
    // already in that format. Returns true when it has served the response, false to let the caller stream
    // the original file. Every fall-through case is deliberate: the feature degrades to passthrough rather
    // than failing a stream.
    private static async Task<bool> TryTranscodeAsync(HttpContext ctx, LibrarySong song)
    {
        var log = ctx.RequestServices.GetService<ILogger>();
        var transcoder = ctx.Transcoder();
        var profileId = ctx.Settings().StreamingProfileId;
        var sourceSuffix = Path.GetExtension(song.FilePath).TrimStart('.');

        // Skip the profile query entirely when transcoding can't apply — it hits the DB.
        if (transcoder is null || profileId == Guid.Empty)
        {
            log?.LogInformation(
                "Subsonic stream '{Title}' [{Suffix}]: passthrough — {Reason}.",
                song.Title, sourceSuffix,
                transcoder is null ? "no transcoder plugin loaded" : "no streaming profile configured");
            return false;
        }

        // A track whose source can synthesise it (a retro tune GStreamer can't decode) has no client-playable
        // original — its raw bytes are a SID/SAP/… program, not audio — so a client's `format=raw` can't be
        // honoured for it. Resolved up front so the decision can override `raw`; reused below to feed the
        // encoder from a live PCM stream rather than the file.
        var decodable = await ResolveDecodableSourceAsync(ctx, song);

        var profile = SubsonicStreamDecision.ResolveTargetProfile(
            transcoderPresent: true,
            profileId,
            ctx.Request.Query["format"].FirstOrDefault(),
            song.FilePath,
            await transcoder.GetProfilesAsync(),
            sourceIsSynthesisedOnly: decodable is not null);
        if (profile is null)
        {
            log?.LogInformation(
                "Subsonic stream '{Title}' [{Suffix}]: passthrough — profile {ProfileId} yields no transcode "
                + "(format=raw, source already matches, or profile missing).",
                song.Title, sourceSuffix, profileId);
            return false;
        }

        // maxBitRate (kbps) caps the encoded rate for a bandwidth-limited client; 0/absent/invalid = no cap.
        var maxBitRate = ParseMaxBitRate(ctx.Request.Query["maxBitRate"].FirstOrDefault());

        // A repeat play is served from the cache as a real file — Content-Length and HTTP range, so the client
        // can seek, which a live progressive transcode can't offer. The key covers the encoder (track +
        // resolved profile), the bitrate cap, and the source file's state (so a replaced file misses).
        var cache = ctx.TranscodeCache();
        var cacheKey = cache.KeyFor(song.Id, profile.Id, maxBitRate, song.FilePath);
        if (cache.TryGetComplete(cacheKey) is { } cachedPath)
        {
            log?.LogInformation("Subsonic stream '{Title}': serving cached {Target}.", song.Title, profile.Suffix);
            await TypedResults.PhysicalFile(cachedPath, profile.ContentType, enableRangeProcessing: true)
                .ExecuteAsync(ctx);
            return true;
        }

        // A synthesised source (resolved above) is encoded from a live PCM stream instead of its file;
        // everything decodable takes the file path. Either way the encoder pushes buffers to the response as it
        // produces them, so playback starts after the first buffer.
        log?.LogInformation(
            "Subsonic stream '{Title}': transcoding {Source} → {Target} (profile '{Profile}'){Cap}{Via}.",
            song.Title, sourceSuffix, profile.Suffix, profile.Name,
            maxBitRate > 0 ? $" ≤{maxBitRate}kbps" : "",
            decodable is null ? "" : " via PCM synthesis");

        // Progressive: no Content-Length (chunked), buffers pushed straight to the response body — and teed
        // into a cache temp as they go, committed only on a clean finish so a disconnect or disk error never
        // caches a partial file. If the temp can't be created, stream uncached rather than fail.
        ctx.Response.ContentType = profile.ContentType;
        var temp = cache.CreateTemp(out var tempPath);
        var output = temp is null ? ctx.Response.Body : new TeeStream(ctx.Response.Body, temp);
        var completed = false;
        try
        {
            if (decodable is not null)
            {
                await using var pcm = await decodable.OpenPcmStreamAsync(song.Id, ctx.RequestAborted);
                await transcoder.TranscodePcmToStreamAsync(
                    pcm.Pcm, pcm.SampleRate, pcm.Channels, profile.Id, output, maxBitRate, ctx.RequestAborted);
            }
            else
            {
                await transcoder.TranscodeToStreamAsync(
                    song.FilePath, profile.Id, output, maxBitRate, ctx.RequestAborted);
            }

            await output.FlushAsync(ctx.RequestAborted);
            completed = output is not TeeStream tee || !tee.SecondaryFaulted;
            log?.LogInformation("Subsonic stream '{Title}': transcode to {Target} complete{Cached}.",
                song.Title, profile.Suffix, temp is not null && completed ? " (cached)" : "");
        }
        catch (OperationCanceledException)
        {
            // The client disconnected mid-stream (skipped/stopped) — expected, not an error. The partial encode
            // is discarded below rather than cached.
        }
        catch (Exception ex)
        {
            log?.LogError(ex, "Subsonic stream '{Title}': transcode to {Target} failed.",
                song.Title, profile.Suffix);
            throw;
        }
        finally
        {
            if (temp is not null)
            {
                await temp.DisposeAsync();
                if (completed)
                {
                    cache.Commit(tempPath, cacheKey);
                }
                else
                {
                    cache.Discard(tempPath);
                }
            }
        }

        return true;
    }

    // Subsonic's maxBitRate is kbps; a non-positive, absent or unparseable value means "no cap". Negatives are
    // meaningless as a ceiling, so they degrade to no cap rather than clamping to nothing.
    private static int ParseMaxBitRate(string? value)
        => int.TryParse(value, out var kbps) && kbps > 0 ? kbps : 0;

    // The decodable-source provider that owns this song, or null when none is loaded / the song's source can
    // be decoded directly. Only consulted on the transcode path, and only when a provider is present, so an
    // album-only server never pays the owning-source lookup.
    private static async Task<IDecodableSourceProvider?> ResolveDecodableSourceAsync(
        HttpContext ctx, LibrarySong song)
    {
        var providers = ctx.DecodableSources().ToList();
        if (providers.Count == 0)
        {
            return null;
        }

        var sourceId = await ctx.Library().FindOwningSourceAsync(song.Id);
        return sourceId is null ? null : providers.FirstOrDefault(p => p.SourceId == sourceId.Value);
    }

    private static async Task GetCoverArtAsync(HttpContext ctx)
    {
        var id = ctx.Request.Query["id"].FirstOrDefault();
        if (id is null)
        {
            ctx.Response.StatusCode = 400;
            return;
        }

        var path = await ctx.Library().GetCoverArtPathAsync(id);
        if (path is null || !File.Exists(path))
        {
            ctx.Response.StatusCode = 404;
            return;
        }

        await SendFileAsync(ctx, path, ContentTypeFor(Path.GetExtension(path)));
    }

    // Resolves the ?id= song and confirms its file exists, setting the response status and returning null on
    // failure so the caller can bail. Shared by stream and download.
    private static async Task<LibrarySong?> ResolveSongAsync(HttpContext ctx)
    {
        var id = ctx.Request.Query["id"].FirstOrDefault();
        if (id is null)
        {
            ctx.Response.StatusCode = 400;
            return null;
        }

        var song = await ctx.Library().GetSongAsync(id);
        if (song is null || !File.Exists(song.FilePath))
        {
            ctx.Response.StatusCode = 404;
            return null;
        }

        return song;
    }

    private static async Task SendFileAsync(HttpContext ctx, string path, string contentType)
    {
        ctx.Response.ContentType = contentType;
        ctx.Response.ContentLength = new FileInfo(path).Length;
        await ctx.Response.SendFileAsync(path, ctx.RequestAborted);
    }
}

// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Streaming;

namespace Subsonic.Plugin;

// The pure decision behind stream transcoding: given the configured profile, the client's request and the
// source, which profile (if any) should the stream be transcoded into? Extracted from the endpoint so the
// branch logic — disabled, the client's raw bypass, a deleted profile, an already-matching format — is
// unit-testable without an HTTP context. Returning null means "serve the original file".
internal static class SubsonicStreamDecision
{
    public static StreamProfileInfo? ResolveTargetProfile(
        bool transcoderPresent,
        Guid configuredProfileId,
        string? formatQuery,
        string sourceFilePath,
        IReadOnlyList<StreamProfileInfo> availableProfiles,
        bool sourceIsSynthesisedOnly)
    {
        // Nothing to transcode with, or transcoding is off.
        if (!transcoderPresent || configuredProfileId == Guid.Empty)
        {
            return null;
        }

        // The Subsonic client explicitly asked for the untranscoded original — honoured for a real audio file
        // the client can decode. A synthesised-only source (a retro tune GStreamer can't decode) has no
        // playable "original": its raw bytes are a SID/SAP/… program no client can render, so `raw` is
        // meaningless for it. Some clients (Substreamer) send `raw` unconditionally; obeying it would serve
        // unplayable bytes, so for these sources we ignore `raw` and transcode to the configured default.
        if (!sourceIsSynthesisedOnly
            && string.Equals(formatQuery, "raw", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        // The configured profile is the default streaming format; a client that names a specific `format`,
        // and for which the user has an encoding profile producing it, overrides that default — so the client
        // receives the container it can actually play. A named format no profile produces (or no format at
        // all) falls back to the configured default, best-effort, as Subsonic servers do. That default may no
        // longer exist (deleted after being set), in which case there's nothing to transcode with.
        var target = ResolveByFormat(formatQuery, availableProfiles)
                     ?? availableProfiles.FirstOrDefault(p => p.Id == configuredProfileId);
        if (target is null)
        {
            return null;
        }

        // The source is already in the target format — sending it re-encoded would only lose quality.
        var sourceSuffix = Path.GetExtension(sourceFilePath).TrimStart('.');
        return string.Equals(sourceSuffix, target.Suffix, StringComparison.OrdinalIgnoreCase) ? null : target;
    }

    // The available profile whose produced suffix matches an explicit, non-raw `format` request, or null when
    // the client named no format (or named one no profile produces — the caller then uses the default).
    private static StreamProfileInfo? ResolveByFormat(
        string? formatQuery, IReadOnlyList<StreamProfileInfo> availableProfiles)
        => string.IsNullOrWhiteSpace(formatQuery)
            ? null
            : availableProfiles.FirstOrDefault(
                p => string.Equals(p.Suffix, formatQuery, StringComparison.OrdinalIgnoreCase));
}
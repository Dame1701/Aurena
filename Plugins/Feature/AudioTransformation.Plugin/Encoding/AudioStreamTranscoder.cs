// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Streaming;

namespace AudioTransformation.Plugin.Encoding;

/// <summary>
///     The plugin's implementation of the Core <see cref="IStreamTranscoder" /> seam: a thin adapter that
///     exposes the user's encoding profiles and the shared <see cref="IAudioEncoder" /> to an out-of-assembly
///     consumer (the Subsonic server) without leaking <see cref="EncodingProfileItem" /> across the boundary.
///     It adds no encoding logic of its own — it resolves a profile by id and hands it to the same encoder the
///     workflow <c>encode</c> node uses.
/// </summary>
internal sealed class AudioStreamTranscoder(
    IEncodingProfileService profiles,
    IAudioEncoder encoder) : IStreamTranscoder
{
    public async Task<IReadOnlyList<StreamProfileInfo>> GetProfilesAsync()
    {
        var items = await profiles.GetAllAsync();
        return items.Select(Describe).ToList();
    }

    public async Task TranscodeToStreamAsync(
        string inputPath, Guid profileId, Stream output, int maxBitRateKbps,
        CancellationToken cancellationToken)
    {
        await encoder.EncodeToStreamAsync(
            inputPath, output, await ResolveProfileAsync(profileId), maxBitRateKbps, cancellationToken);
    }

    public async Task TranscodePcmToStreamAsync(
        Stream pcm, int sampleRate, int channels, Guid profileId, Stream output, int maxBitRateKbps,
        CancellationToken cancellationToken)
    {
        await encoder.EncodePcmToStreamAsync(
            pcm, sampleRate, channels, output, await ResolveProfileAsync(profileId), maxBitRateKbps,
            cancellationToken);
    }

    private async Task<EncodingProfileItem> ResolveProfileAsync(Guid profileId)
        => await profiles.FindAsync(profileId)
           ?? throw new InvalidOperationException($"No encoding profile with id {profileId}.");

    private StreamProfileInfo Describe(EncodingProfileItem item)
    {
        // The streaming suffix, not the file suffix: AAC streams as ADTS (aac), not M4A.
        return new StreamProfileInfo(
            item.Id, item.Name, profiles.StreamingFileExtensionFor(item), profiles.StreamingContentTypeFor(item));
    }
}

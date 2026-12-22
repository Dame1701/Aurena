// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using TagLib;
using TagLib.Id3v2;
using TagLib.Mpeg4;
using File = TagLib.File;
using Tag = TagLib.Id3v2.Tag;

namespace Albums.Plugin.Metadata;

// The TagLib adapter behind ITagReader: translates a TagLib.File into an immutable EmbeddedTags inside the
// read itself, so a read the caller has stopped waiting for has nothing of the caller's to write to.
internal sealed class TagLibTagReader : ITagReader
{
    internal TimeSpan ReadTimeout { get; init; } = TimeSpan.FromSeconds(10);

    // TagLib cannot be interrupted once it has started reading, so a stalled read can only be walked away
    // from: the caller stops waiting after ReadTimeout (TimeoutException) and the read finishes, or hangs, on
    // its own thread. A cancelled <paramref name="ct" /> surfaces as an OperationCanceledException — the user
    // stopping the scan, which is not a slow file.
    public async Task<EmbeddedTags> ReadAsync(string filePath, CancellationToken ct = default)
    {
        // WaitAsync hands back a read that has already finished without looking at the token, so a cancel
        // that arrived first would be swallowed whenever the read won the race. Check it up front.
        ct.ThrowIfCancellationRequested();
        var reading = Task.Run(() => Read(filePath), CancellationToken.None);

        try
        {
            return await reading.WaitAsync(ReadTimeout, ct);
        }
        catch (TimeoutException)
        {
            _ = reading.ContinueWith(
                abandoned => abandoned.Exception, TaskContinuationOptions.OnlyOnFaulted);
            throw;
        }
    }

    private static EmbeddedTags Read(string filePath)
    {
        using var file = File.Create(new ReadOnlyFileAbstraction(filePath));
        var tag = file.Tag;

        return new EmbeddedTags(
            tag.Title ?? string.Empty,
            tag.GetLikelyArtist(),
            tag.Album ?? string.Empty,
            tag.Year,
            tag.Track,
            tag.Disc,
            tag.MusicBrainzTrackId ?? string.Empty,
            tag.Genres?.Where(g => !string.IsNullOrWhiteSpace(g)).ToList() ?? [],
            file.Properties.Duration,
            // The free loudness path: a file already carrying ReplayGain tags gets a measurement with zero
            // decoding. Failing that, fall back to Apple's Sound Check (iTunNORM) — the only loudness data an
            // iTunes-ripped library usually carries. Null when neither is present.
            LoudnessTags.FromReplayGain(
                tag.ReplayGainTrackGain, tag.ReplayGainTrackPeak, tag.ReplayGainAlbumGain, tag.ReplayGainAlbumPeak)
            ?? SoundCheck.FromITunNorm(ReadITunNorm(file)));
    }

    // Sound Check lives in a format-specific place TagLib doesn't surface on the unified Tag: an iTunes
    // freeform atom on m4a, and an ID3v2 COMM (occasionally TXXX) frame on mp3. Both are what iTunes
    // writes. Returns null when the file carries no iTunNORM.
    private static string? ReadITunNorm(File file)
    {
        if (file.GetTag(TagTypes.Apple) is AppleTag apple)
        {
            var box = apple.GetDashBox("com.apple.iTunes", "iTunNORM");
            if (!string.IsNullOrWhiteSpace(box))
            {
                return box;
            }
        }

        if (file.GetTag(TagTypes.Id3v2) is Tag id3)
        {
            foreach (var comment in id3.GetFrames<CommentsFrame>())
            {
                if (string.Equals(comment.Description, "iTunNORM", StringComparison.OrdinalIgnoreCase))
                {
                    return comment.Text;
                }
            }

            var userText = UserTextInformationFrame.Get(id3, "iTunNORM", false);
            if (userText is not null && userText.Text.Length > 0)
            {
                return string.Join(" ", userText.Text);
            }
        }

        return null;
    }

    private sealed class ReadOnlyFileAbstraction(string path) : File.IFileAbstraction
    {
        public string Name => path;
        public Stream ReadStream => new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        public Stream WriteStream => throw new NotSupportedException();

        public void CloseStream(Stream stream)
        {
            stream.Close();
        }
    }
}

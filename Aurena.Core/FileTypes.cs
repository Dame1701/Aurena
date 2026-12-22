// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.TypedIds;

namespace Aurena.Core;

public static class FileTypes
{
    private const string ArtworkFilename = "folder.jpg";
    public const string ArtworkStoreName = ".artwork";
    public const string MetadataStoreName = ".metadata";

    // The music file extensions (lower-case, no leading dot) the album library recognises. The single
    // source of truth behind IsMusicFile, the album scanner's file-type filter for the scan coordinator
    // (AlbumMediaLibrary.FileExtensions) *and* the Albums engine's routing key
    // (AlbumEngineContributor.Extensions). One set, because two were two spellings of one claim and had
    // drifted: `mp4` was scanned and imported with no engine registered to play it.
    public static readonly IReadOnlySet<string> MusicExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "mp3",
        "ogg",
        "wav",
        "mp4",
        "m4a",
        "aac",
        "flac",
        "wma",
        "opus",
        // Lossless and lossy formats added in the audio-format Step 1. The decoders are all in the
        // bundled GStreamer (APE, Musepack and 16-bit AIFF via gst-libav; WavPack and 24-bit AIFF via the
        // `wavpack` and `aiff` plugins the trim scripts now keep), so these are packaging, not decoding.
        // Two extensions are deliberately absent. `wvc`: a WavPack hybrid correction file is not a track of
        // its own and would import as a phantom one. `aifc`: TagLib 2.3 registers no handler for it and its
        // AIFF reader rejects an AIFF-C body outright ("File form type is not AIFF"), so an AIFF-C file can
        // only ever be a scan error — measured, not assumed.
        "aiff",
        "aif",
        "wv",
        "ape",
        "mpc",
        "mpp",
        // TTA (True Audio), a lossless codec from ~2002 that FLAC outlived. It needed no bundling change —
        // avdemux_tta and avdec_tta come from gst-libav, which APE and Musepack already require — but it did
        // need a TagLib reader: TagLibSharp registers no handler for `tta`, so before Albums.Plugin's
        // TrueAudioFile every .tta was an UnsupportedFormatException and could never be imported at all.
        "tta"
    };

    private static readonly IReadOnlySet<string> OsJunkFileNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        ".DS_Store",
        "Thumbs.db",
        "desktop.ini"
    };

    // OS-generated files that sit inside a media folder without being media. The AppleDouble sidecars
    // matter most: macOS writes a "._Name.ext" companion beside every file it touches on a non-HFS volume,
    // and because that companion keeps the original extension an extension-only filter claims it as media.
    // Whatever then reads it fails — a retro module reports "no player for this format", an audio file
    // fails to decode — once per real file in the tree. The rest are the familiar per-folder droppings.
    public static bool IsOsJunkFile(string filePath)
    {
        var name = Path.GetFileName(filePath);
        return name.StartsWith("._", StringComparison.Ordinal) || OsJunkFileNames.Contains(name);
    }

    public static string GetArtworkStorePath(string poolRootPath, AlbumId albumId)
        => Path.Combine(poolRootPath, ArtworkStoreName, $"{albumId}.jpg");

    // Extension *and* not OS junk: a "._track.mp3" AppleDouble sidecar carries a music extension but holds
    // Finder metadata, so anything that treats it as audio imports a garbage track or fails to decode.
    public static bool IsMusicFile(string filePath)
        => !IsOsJunkFile(filePath)
           && MusicExtensions.Contains(Path.GetExtension(filePath).TrimStart('.'));

    public static bool IsArtworkFile(string filePath)
    {
        var fi = new FileInfo(filePath);
        return fi.Name.Equals(ArtworkFilename, StringComparison.CurrentCultureIgnoreCase);
    }

    public static string CreateArtworkFilename(string albumDirectory)
        => Path.Combine(albumDirectory, ArtworkFilename);

    public static bool IsSupportedFile(string filePath)
        => IsMusicFile(filePath) || IsArtworkFile(filePath);
}
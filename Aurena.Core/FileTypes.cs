// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.TypedIds;

namespace Aurena.Core;

public static class FileTypes
{
    private const string ArtworkFilename = "folder.jpg";
    public const string ArtworkStoreName = ".artwork";
    public const string MetadataStoreName = ".metadata";

    // The music file extensions (lower-case, no leading dot) the album library recognises. Exposed as
    // the album scanner's file-type filter for the scan coordinator, and the single source of truth
    // behind IsMusicFile.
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
        "opus"
    };

    public static string GetArtworkStorePath(string poolRootPath, AlbumId albumId)
        => Path.Combine(poolRootPath, ArtworkStoreName, $"{albumId}.jpg");

    public static bool IsMusicFile(string filePath)
        => MusicExtensions.Contains(Path.GetExtension(filePath).TrimStart('.'));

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
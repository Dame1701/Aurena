// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace MusicPlayer.Core;

public static class FileTypes
{
    private const string ArtworkFilename = "folder.jpg";
    
    public static bool IsMusicFile(string filePath)
    {
        var fi = new FileInfo(filePath);
        return fi.Extension.Equals(".mp3", StringComparison.CurrentCultureIgnoreCase) ||
               fi.Extension.Equals(".ogg", StringComparison.CurrentCultureIgnoreCase) ||
               fi.Extension.Equals(".wav", StringComparison.CurrentCultureIgnoreCase) ||
               fi.Extension.Equals(".mp4", StringComparison.CurrentCultureIgnoreCase) ||
               fi.Extension.Equals(".m4a", StringComparison.CurrentCultureIgnoreCase) ||
               fi.Extension.Equals(".aac", StringComparison.CurrentCultureIgnoreCase) ||
               fi.Extension.Equals(".flac", StringComparison.CurrentCultureIgnoreCase);
    }
    
    public static bool IsArtworkFile(string filePath)
    {
        var fi = new FileInfo(filePath);
        return fi.Name.Equals(ArtworkFilename, StringComparison.CurrentCultureIgnoreCase);
    }

    public static string CreateArtworkFilename(string albumDirectory)
    {
        return Path.Combine(albumDirectory, ArtworkFilename);
    }
    
    public static bool IsSupportedFile(string filePath)
    {
        return IsMusicFile(filePath) || IsArtworkFile(filePath);
    }
}
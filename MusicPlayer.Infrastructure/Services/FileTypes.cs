namespace MusicPlayer.Infrastructure.Services;

internal static class FileTypes
{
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
        return fi.Name.Equals("folder.jpg", StringComparison.CurrentCultureIgnoreCase);
    }

    public static bool IsSupportedFile(string filePath)
    {
        return IsMusicFile(filePath) || IsArtworkFile(filePath);
    }
}
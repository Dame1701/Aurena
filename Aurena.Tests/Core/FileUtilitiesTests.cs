using Aurena.Core;

namespace Aurena.Tests.Core;

// FileUtilities is the single definition of the media-pool relative⇄absolute boundary plus the
// filename-safety rules (invalid chars, Windows reserved names, conflict resolution). Pure logic,
// no disk access on these paths.
public class FileUtilitiesTests
{
    // ── Relative ⇄ absolute ──────────────────────────────────────────────────────

    [Fact]
    public void ToAbsolutePath_CombinesRelativeWithRoot()
    {
        // Arrange / Act
        var result = FileUtilities.ToAbsolutePath("/music", "Artist/Album/01.flac");

        // Assert
        Assert.Equal(Path.Combine("/music", "Artist/Album/01.flac"), result);
    }

    [Fact]
    public void ToAbsolutePath_LeavesAlreadyRootedPathUntouched()
    {
        // Arrange
        var rooted = Path.Combine(Path.GetTempPath(), "x.flac");

        // Act
        var result = FileUtilities.ToAbsolutePath("/music", rooted);

        // Assert
        Assert.Equal(rooted, result);
    }

    [Fact]
    public void ToRelativePath_LeavesAlreadyRelativePathUntouched()
    {
        // Arrange / Act
        var result = FileUtilities.ToRelativePath("/music", "Artist/Album/01.flac");

        // Assert
        Assert.Equal("Artist/Album/01.flac", result);
    }

    [Fact]
    public void RelativeAbsolute_RoundTrip()
    {
        // Arrange
        const string root = "/music";
        var absolute = FileUtilities.ToAbsolutePath(root, "Artist/Album/01.flac");

        // Act
        var relative = FileUtilities.ToRelativePath(root, absolute);

        // Assert
        Assert.Equal("Artist/Album/01.flac", relative);
    }

    // ── SanitizeFileName ─────────────────────────────────────────────────────────

    [Fact]
    public void SanitizeFileName_ReplacesInvalidCharactersWithUnderscore()
    {
        // Arrange / Act
        var result = FileUtilities.SanitizeFileName("AC/DC: Back<In>Black");

        // Assert
        Assert.Equal("AC_DC_ Back_In_Black", result);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void SanitizeFileName_BlankInput_ReturnsFallback(string input)
    {
        // Arrange / Act
        var result = FileUtilities.SanitizeFileName(input);

        // Assert
        Assert.Equal("Unknown", result);
    }

    [Fact]
    public void SanitizeFileName_TrimsTrailingDotsAndSpaces()
    {
        // Arrange / Act
        var result = FileUtilities.SanitizeFileName("  Album. ");

        // Assert
        Assert.Equal("Album", result);
    }

    [Fact]
    public void SanitizeFileName_PrefixesWindowsReservedNames()
    {
        // Arrange / Act
        var con = FileUtilities.SanitizeFileName("CON");
        var nul = FileUtilities.SanitizeFileName("NUL.flac");

        // Assert — CON/NUL are reserved on Windows; the stem is detected and prefixed so the name is safe.
        Assert.Equal("_CON", con);
        Assert.Equal("_NUL.flac", nul);
    }

    [Fact]
    public void SanitizeFileName_AllInvalidChars_ReturnsFallback()
    {
        // Arrange / Act — after replacement this is all underscores/dots, which trims to empty → fallback.
        var result = FileUtilities.SanitizeFileName("...");

        // Assert
        Assert.Equal("Unknown", result);
    }

    // ── FormatTrackFileName ──────────────────────────────────────────────────────

    [Fact]
    public void FormatTrackFileName_PadsIndexAndNormalisesExtension()
    {
        // Arrange / Act
        var result = FileUtilities.FormatTrackFileName(3, "My Song", "flac");

        // Assert
        Assert.Equal("03 - My Song.flac", result);
    }

    [Fact]
    public void FormatTrackFileName_AcceptsExtensionWithLeadingDot()
    {
        // Arrange / Act
        var result = FileUtilities.FormatTrackFileName(12, "Track", ".mp3");

        // Assert
        Assert.Equal("12 - Track.mp3", result);
    }

    // ── ResolveNameConflict ──────────────────────────────────────────────────────

    [Fact]
    public void ResolveNameConflict_ReturnsNameWhenFree()
    {
        // Arrange / Act
        var result = FileUtilities.ResolveNameConflict("Album", _ => false);

        // Assert
        Assert.Equal("Album", result);
    }

    [Fact]
    public void ResolveNameConflict_AppendsFirstFreeSuffix()
    {
        // Arrange
        var taken = new HashSet<string>
        {
            "Album",
            "Album_1"
        };

        // Act
        var result = FileUtilities.ResolveNameConflict("Album", taken.Contains);

        // Assert
        Assert.Equal("Album_2", result);
    }
}
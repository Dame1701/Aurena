// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Runtime.Versioning;
using Aurena.Core;

namespace Aurena.Tests.Core;

// FileUtilities is the single definition of the media-pool relative⇄absolute boundary plus the
// filename-safety rules (invalid chars, Windows reserved names, conflict resolution). Pure logic
// apart from the writability probe at the bottom, which is empirical by design and so has to touch
// a real directory to mean anything.
public class FileUtilitiesTests
{
    // ── Relative ⇄ absolute ──────────────────────────────────────────────────────

    [Fact]
    public void ToAbsolutePath_CombinesRelativeWithRoot()
    {
        // Arrange / Act
        var result = FileUtilities.ToAbsolutePath("/music", "Artist/Album/01.flac");

        // Assert
        Assert.Equal(Path.Combine("/music", "Artist", "Album", "01.flac"), result);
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

    // ── Reveal-in-file-manager argument builders ─────────────────────────────────
    // The fiddly per-desktop argument construction for RevealInFileManager; the Process.Start itself is a
    // thin dispatch that can only be verified by hand on each OS, but the argument strings are pure.

    [Fact]
    public void BuildWindowsSelectArguments_QuotesOnlyThePath_LeavingTheSelectPrefixBare()
    {
        // Arrange / Act — explorer needs `/select,` unquoted and the path quoted; anything else fails to select.
        var args = FileUtilities.BuildWindowsSelectArguments(@"C:\Music\My Song.flac");

        // Assert
        Assert.Equal("/select,\"C:\\Music\\My Song.flac\"", args);
    }

    [Fact]
    public void ToFileUri_ProducesAFileUri_PercentEncodingSpaces()
    {
        // Arrange — an absolute path with a space, valid on whatever OS the test runs on.
        var path = Path.Combine(Path.GetTempPath(), "My Song.flac");

        // Act
        var uri = FileUtilities.ToFileUri(path);

        // Assert — the canonical file:// form, with the space encoded so it survives as one dbus argument.
        Assert.StartsWith("file://", uri);
        Assert.Contains("My%20Song.flac", uri);
        Assert.DoesNotContain(' ', uri);
    }

    [Fact]
    public void BuildFreedesktopShowItemsArguments_CallsShowItemsWithAFileUriArrayAndEmptyStartupId()
    {
        // Arrange
        var path = Path.Combine(Path.GetTempPath(), "tune.sid");

        // Act
        var args = FileUtilities.BuildFreedesktopShowItemsArguments(path);

        // Assert — the exact D-Bus method call the freedesktop file managers implement.
        Assert.Equal(
        [
            "--session",
            "--dest=org.freedesktop.FileManager1",
            "--type=method_call",
            "/org/freedesktop/FileManager1",
            "org.freedesktop.FileManager1.ShowItems",
            $"array:string:{FileUtilities.ToFileUri(path)}",
            "string:"
        ], args);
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

    // ── Writability probe ────────────────────────────────────────────────────────

    [Fact]
    public void IsDirectoryWritable_IsTrue_ForAnOrdinaryWritableDirectory()
    {
        // Arrange
        using var directory = new TemporaryDirectory();

        // Act / Assert
        Assert.True(FileUtilities.IsDirectoryWritable(directory.Path));
    }

    [Fact]
    public void IsDirectoryWritable_IsFalse_ForADirectoryThatDoesNotExist()
    {
        // Arrange
        var missing = Path.Combine(Path.GetTempPath(), $"aurena-missing-{Guid.NewGuid():N}");

        // Act / Assert
        Assert.False(FileUtilities.IsDirectoryWritable(missing));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void IsDirectoryWritable_IsFalse_ForAnEmptyPath(string path)
    {
        Assert.False(FileUtilities.IsDirectoryWritable(path));
    }

    // A file is not a directory, and Directory.Exists says so — the guard that stops the probe trying
    // to create a child path underneath something that cannot have children.
    [Fact]
    public void IsDirectoryWritable_IsFalse_ForAFilePath()
    {
        // Arrange
        using var directory = new TemporaryDirectory();
        var file = Path.Combine(directory.Path, "not-a-directory.txt");
        File.WriteAllText(file, "x");

        // Act / Assert
        Assert.False(FileUtilities.IsDirectoryWritable(file));
    }

    // The probe must answer the question without becoming part of the answer: a stray probe file in an
    // export destination would show up in the user's output folder.
    [Fact]
    public void IsDirectoryWritable_LeavesNothingBehind()
    {
        // Arrange
        using var directory = new TemporaryDirectory();

        // Act
        FileUtilities.IsDirectoryWritable(directory.Path);

        // Assert
        Assert.Empty(Directory.EnumerateFileSystemEntries(directory.Path));
    }

    // The one case that proves the probe actually probes rather than trusting Directory.Exists.
    // The platform attributes tell the analyser what UnprivilegedPosixFact already enforces at run time —
    // SetUnixFileMode is unreachable elsewhere, so this states the guarantee rather than adding a second one.
    [UnprivilegedPosixFact]
    [SupportedOSPlatform("linux")]
    [SupportedOSPlatform("macos")]
    public void IsDirectoryWritable_IsFalse_ForAReadOnlyDirectory()
    {
        // Arrange
        using var directory = new TemporaryDirectory();
        File.SetUnixFileMode(directory.Path, UnixFileMode.UserRead | UnixFileMode.UserExecute);

        try
        {
            // Act / Assert
            Assert.False(FileUtilities.IsDirectoryWritable(directory.Path));
        }
        finally
        {
            // Restore write permission so the fixture can clean itself up.
            File.SetUnixFileMode(
                directory.Path,
                UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    private sealed class TemporaryDirectory : IDisposable
    {
        public TemporaryDirectory()
        {
            Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"aurena-test-{Guid.NewGuid():N}");
            Directory.CreateDirectory(Path);
        }

        public string Path { get; }

        public void Dispose()
        {
            try
            {
                Directory.Delete(Path, true);
            }
            catch (Exception)
            {
                // A test fixture that cannot tidy up must not fail the run it was only supporting.
            }
        }
    }
}
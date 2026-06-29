// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Microsoft.Extensions.Logging.Abstractions;
using Podcast.Plugin.Files;

namespace Podcast.Plugin.Tests;

public sealed class FileCopyServiceTests : IDisposable
{
    private readonly string _root;
    private readonly FileCopyService _service = new(NullLogger<FileCopyService>.Instance);

    public FileCopyServiceTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "aurena-filecopy-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_root))
            {
                Directory.Delete(_root, true);
            }
        }
        catch
        {
            // best-effort temp cleanup
        }
    }

    [Fact]
    public async Task CopyDirectoryAsync_CopiesAllFilesPreservingStructure()
    {
        // Arrange
        var source = CreateDir("src");
        WriteFile(source, "a.mp3", "one");
        WriteFile(source, Path.Combine("nested", "b.mp3"), "two");
        var dest = Path.Combine(_root, "dst");

        // Act
        var result = await _service.CopyDirectoryAsync(source, dest, new FileCopyOptions());

        // Assert
        Assert.True(result.Success);
        Assert.Equal(2, result.FilesCopied);
        Assert.Equal("one", File.ReadAllText(Path.Combine(dest, "a.mp3")));
        Assert.Equal("two", File.ReadAllText(Path.Combine(dest, "nested", "b.mp3")));
        Assert.True(Directory.Exists(source), "copy (not move) must leave the source in place");
    }

    [Fact]
    public async Task CopyDirectoryAsync_WithDeleteSourceOnSuccess_RemovesSource()
    {
        // Arrange
        var source = CreateDir("src");
        WriteFile(source, "a.mp3", "one");
        var dest = Path.Combine(_root, "dst");

        // Act
        var result = await _service.CopyDirectoryAsync(
            source, dest, new FileCopyOptions
            {
                DeleteSourceOnSuccess = true
            });

        // Assert
        Assert.True(result.Success);
        Assert.False(Directory.Exists(source), "move must delete the source");
        Assert.True(File.Exists(Path.Combine(dest, "a.mp3")));
    }

    [Fact]
    public async Task CopyDirectoryAsync_MissingOrEmptySource_ReturnsEmpty()
    {
        // Arrange
        var missing = Path.Combine(_root, "nope");

        // Act
        var result = await _service.CopyDirectoryAsync(missing, Path.Combine(_root, "dst"), new FileCopyOptions());

        // Assert
        Assert.True(result.Success);
        Assert.Equal(0, result.FilesCopied);
    }

    [Fact]
    public async Task CopyDirectoryAsync_ReportsProgressForEveryFile()
    {
        // Arrange
        var source = CreateDir("src");
        WriteFile(source, "a.mp3", "1");
        WriteFile(source, "b.mp3", "2");
        WriteFile(source, "c.mp3", "3");
        var reports = new List<FileCopyProgress>();
        var gate = new object();
        // Progress<T> marshals callbacks via the thread pool, so they can arrive concurrently
        // and out of order — guard the list and assert on the set, not the arrival order.
        var progress = new Progress<FileCopyProgress>(p =>
        {
            lock (gate)
            {
                reports.Add(p);
            }
        });

        // Act
        var result = await _service.CopyDirectoryAsync(
            source, Path.Combine(_root, "dst"), new FileCopyOptions(), progress);

        // Assert
        Assert.True(result.Success);
        await WaitForAsync(() =>
        {
            lock (gate)
            {
                return reports.Count >= 3;
            }
        });
        lock (gate)
        {
            Assert.All(reports, r => Assert.Equal(3, r.TotalFiles));
            Assert.Equal(3, reports.Max(r => r.FilesCompleted));
        }
    }

    [Fact]
    public async Task CopyDirectoryAsync_WhenDestinationCannotBeCreated_FailsWithoutLeak()
    {
        // Arrange
        var source = CreateDir("src");
        WriteFile(source, "a.mp3", "one");
        // A file already occupies the destination path, so creating it as a directory throws.
        var dest = Path.Combine(_root, "dst");
        File.WriteAllText(dest, "in the way");

        // Act
        var result = await _service.CopyDirectoryAsync(source, dest, new FileCopyOptions());

        // Assert
        Assert.False(result.Success);
        Assert.False(Directory.Exists(dest), "failure must not leave a stray destination directory");
    }

    [Fact]
    public async Task CopyDirectoryAsync_FailureWhenDestExisted_PreservesPreexistingContent()
    {
        // Arrange
        var source = CreateDir("src");
        WriteFile(source, "first.mp3", "first");
        WriteFile(source, "second.mp3", "second");
        var dest = CreateDir("dst");
        WriteFile(dest, "existing.mp3", "keep");
        // Force a mid-copy failure: second.mp3's destination is an (un-writable) directory.
        Directory.CreateDirectory(Path.Combine(dest, "second.mp3"));

        // Act
        var result = await _service.CopyDirectoryAsync(source, dest, new FileCopyOptions());

        // Assert
        Assert.False(result.Success);
        Assert.Equal("keep", File.ReadAllText(Path.Combine(dest, "existing.mp3")));
        Assert.False(File.Exists(Path.Combine(dest, "first.mp3")), "copied files must be rolled back");
    }

    private string CreateDir(string name)
    {
        var path = Path.Combine(_root, name);
        Directory.CreateDirectory(path);
        return path;
    }

    private static void WriteFile(string dir, string relativePath, string contents)
    {
        var full = Path.Combine(dir, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, contents);
    }

    private static async Task WaitForAsync(Func<bool> condition)
    {
        for (var i = 0; i < 50 && !condition(); i++)
        {
            await Task.Delay(10);
        }
    }
}
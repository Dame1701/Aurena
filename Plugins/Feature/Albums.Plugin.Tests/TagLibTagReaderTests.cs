// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Metadata;

namespace Albums.Plugin.Tests;

// The TagLib adapter's contract: a real tagged file in, an immutable EmbeddedTags out.
public sealed class TagLibTagReaderTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"tagreader-{Guid.NewGuid():N}");

    public TagLibTagReaderTests() => Directory.CreateDirectory(_folder);

    public void Dispose() => Directory.Delete(_folder, true);

    [Fact]
    public async Task ReadAsync_TranslatesTheFilesTags()
    {
        var path = Path.Combine(_folder, "01.wav");
        WavFixture.Write(path, "A Song", "An Album", "An Artist", 4);

        var tags = await new TagLibTagReader().ReadAsync(path);

        Assert.Equal("A Song", tags.Title);
        Assert.Equal("An Album", tags.Album);
        Assert.Equal("An Artist", tags.Artist);
        Assert.Equal(4u, tags.TrackNumber);
        Assert.Null(tags.Loudness);
    }

    [Fact]
    public async Task ReadAsync_CancelledBeforeItStarts_ThrowsCancellationNotTimeout()
    {
        var path = Path.Combine(_folder, "01.wav");
        WavFixture.Write(path, "A Song", "An Album", "An Artist", 1);
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => new TagLibTagReader().ReadAsync(path, cancellation.Token));
    }
}

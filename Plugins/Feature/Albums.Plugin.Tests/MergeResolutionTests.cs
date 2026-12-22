// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Tools.MergeAlbum;

namespace Albums.Plugin.Tests;

// MergeResolution decides how a completed merge attempt is surfaced. The bug it guards against: a merge that
// threw was swallowed and looked identical to a cancel, so the user saw nothing. A failure must therefore
// produce an error to show (carrying the reason, in the words the reader gets rather than the framework's),
// while a cancel and a success stay silent.
public sealed class MergeResolutionTests
{
    [Fact]
    public void Resolve_WithFailure_SurfacesErrorCarryingTheReason()
    {
        // ENOSPC — a merge is a copy, so running out of room is the failure the reader most needs named.
        var resolution = MergeResolution.Resolve(null, new IOException("No space left on device", 28));

        Assert.True(resolution.ShouldShowError);
        Assert.Equal("Merge failed", resolution.ErrorTitle);
        Assert.Contains("no room left on the disk", resolution.ErrorMessage, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("No space left on device", resolution.ErrorMessage);
        Assert.Null(resolution.NewDirectory);
    }

    [Fact]
    public void Resolve_WithCancel_StaysSilent()
    {
        var resolution = MergeResolution.Resolve(null, null);

        Assert.False(resolution.ShouldShowError);
        Assert.Null(resolution.ErrorMessage);
        Assert.Null(resolution.NewDirectory);
    }

    [Fact]
    public void Resolve_WithSuccess_ReturnsDirectorySilently()
    {
        var resolution = MergeResolution.Resolve("/music/Album_merged", null);

        Assert.False(resolution.ShouldShowError);
        Assert.Null(resolution.ErrorMessage);
        Assert.Equal("/music/Album_merged", resolution.NewDirectory);
    }
}
// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Albums.Plugin.Tools.MergeAlbum;

namespace Albums.Plugin.Tests;

// MergeResolution decides how a completed merge attempt is surfaced. The bug it guards against: a merge that
// threw was swallowed and looked identical to a cancel, so the user saw nothing. A failure must therefore
// produce an error to show (with the underlying reason), while a cancel and a success stay silent.
public sealed class MergeResolutionTests
{
    [Fact]
    public void Resolve_WithFailure_SurfacesErrorCarryingTheReason()
    {
        var resolution = MergeResolution.Resolve(result: null, failure: new IOException("disk full"));

        Assert.True(resolution.ShouldShowError);
        Assert.Equal("Merge failed", resolution.ErrorTitle);
        Assert.Contains("disk full", resolution.ErrorMessage);
        Assert.Null(resolution.NewDirectory);
    }

    [Fact]
    public void Resolve_WithCancel_StaysSilent()
    {
        var resolution = MergeResolution.Resolve(result: null, failure: null);

        Assert.False(resolution.ShouldShowError);
        Assert.Null(resolution.ErrorMessage);
        Assert.Null(resolution.NewDirectory);
    }

    [Fact]
    public void Resolve_WithSuccess_ReturnsDirectorySilently()
    {
        var resolution = MergeResolution.Resolve(result: "/music/Album_merged", failure: null);

        Assert.False(resolution.ShouldShowError);
        Assert.Null(resolution.ErrorMessage);
        Assert.Equal("/music/Album_merged", resolution.NewDirectory);
    }
}

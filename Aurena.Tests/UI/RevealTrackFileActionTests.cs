// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core;
using Aurena.Core.Abstractions;
using Aurena.Core.Models;
using Aurena.UI.TrackList;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Aurena.Tests.UI;

// The host-provided "Locate file in file system" row action offers itself only for tracks that resolve to a
// real local file (IFileTrack — album tracks, retro subsongs), never for a streaming/URL track that has no
// file to reveal. That gate is the whole contract worth pinning; the reveal itself is an OS shell-out.
public sealed class RevealTrackFileActionTests
{
    private static readonly TrackCollection Collection = new()
    {
        CollectionId = Guid.NewGuid()
    };

    private static RevealTrackFileAction Action()
        => new(Substitute.For<IMediaPoolService>(), NullLogger<RevealTrackFileAction>.Instance);

    [Fact]
    public void CanExecute_IsTrue_ForAFileBackedTrack()
    {
        var fileTrack = Substitute.For<IFileTrack>();
        var context = new TrackActionContext(fileTrack, Collection, 0);

        Assert.True(Action().CanExecute(context));
    }

    [Fact]
    public void CanExecute_IsFalse_ForAPlainTrack_WithNoLocalFile()
    {
        // SharedTestData.Track is a plain ITrack (a streaming/URL track's shape), not an IFileTrack.
        var context = new TrackActionContext(SharedTestData.Track(), Collection, 0);

        Assert.False(Action().CanExecute(context));
    }
}
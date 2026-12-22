// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Metadata;
using System.Collections.ObjectModel;
using Albums.Plugin.Tracks;
using NSubstitute;

namespace Albums.Plugin.Tests;

// Configured NSubstitute doubles shared by the editor-workflow tests: a host whose Tracks list is a real
// mutable collection the workflow edits, and dialogs that confirm by default.
internal static class EditorWorkflowTestDoubles
{
    public static IAlbumEditorHost Host()
    {
        var host = Substitute.For<IAlbumEditorHost>();
        var rows = new ObservableCollection<TrackViewModel>();
        host.Tracks.Returns(rows);
        host.When(h => h.MoveTrack(Arg.Any<int>(), Arg.Any<int>())).Do(call => rows.Move(call.ArgAt<int>(0), call.ArgAt<int>(1)));
        return host;
    }

    // The rows behind a Host() double, for a test to set the list up.
    public static ObservableCollection<TrackViewModel> Rows(this IAlbumEditorHost host)
        => (ObservableCollection<TrackViewModel>)host.Tracks;

    public static IEditorDialogs Dialogs()
    {
        var dialogs = Substitute.For<IEditorDialogs>();
        // Accept prompts by default; a test overrides ConfirmAsync(...).Returns(...) when it needs a refusal.
        dialogs.ConfirmAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>()).Returns(true);
        return dialogs;
    }
}
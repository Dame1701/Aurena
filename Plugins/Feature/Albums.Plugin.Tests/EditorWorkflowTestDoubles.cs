// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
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
        host.Tracks.Returns(new ObservableCollection<TrackViewModel>());
        return host;
    }

    public static IEditorDialogs Dialogs()
    {
        var dialogs = Substitute.For<IEditorDialogs>();
        // Accept prompts by default; a test overrides ConfirmAsync(...).Returns(...) when it needs a refusal.
        dialogs.ConfirmAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>()).Returns(true);
        return dialogs;
    }
}
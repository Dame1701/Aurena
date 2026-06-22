using System.Collections.ObjectModel;
using Album.Plugin.Tracks;
using NSubstitute;

namespace Album.Plugin.Tests;

// Configured NSubstitute doubles shared by the editor-workflow tests: a host whose Tracks list is a real
// mutable collection the workflow edits, and dialogs that confirm by default and run their staged work
// inline with a throwaway progress sink.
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
        // The progress runners invoke the supplied work synchronously with throwaway sinks.
        dialogs.RunSaveAsync(Arg.Any<bool>(), Arg.Any<Func<ISaveAlbumProgressReporter, Task>>())
            .Returns(ci => ci.Arg<Func<ISaveAlbumProgressReporter, Task>>()(
                Substitute.For<ISaveAlbumProgressReporter>()));
        dialogs.RunWriteTagsAsync(
                Arg.Any<int>(),
                Arg.Any<Func<IProgress<(int Current, string TrackName)>, CancellationToken, Task>>())
            .Returns(ci => ci.Arg<Func<IProgress<(int Current, string TrackName)>, CancellationToken, Task>>()(
                new Progress<(int, string)>(), CancellationToken.None));
        return dialogs;
    }
}

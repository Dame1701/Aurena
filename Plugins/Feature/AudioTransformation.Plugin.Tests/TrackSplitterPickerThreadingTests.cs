// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Reactive;
using System.Reactive.Linq;
using System.Windows.Input;
using AudioTransformation.Plugin.Encoding;
using AudioTransformation.Plugin.TrackSplitter;
using Aurena.Testing;
using Avalonia.Threading;
using NSubstitute;
using ReactiveUI;

namespace AudioTransformation.Plugin.Tests;

// A picker's answer comes back from ReactiveUI's interaction on whatever thread finished it, which on macOS is
// not the UI thread. What it changes is bound to the timeline control, so it must go through the dispatcher.
public sealed class TrackSplitterPickerThreadingTests : IDisposable
{
    private readonly QueuedDispatcher _dispatcher = new();
    private readonly TrackSplitterViewModel _vm;

    public TrackSplitterPickerThreadingTests()
    {
        var profiles = Substitute.For<IEncodingProfileService>();
        profiles.GetAllAsync().Returns([]);
        _vm = new TrackSplitterViewModel(
            (_, _, _, _, _, _, _) => new TaskCompletionSource<(List<TimeSpan>, TimeSpan, float[])>().Task,
            (_, _, _, _, _, _) => Task.FromResult(new List<string>()),
            Substitute.For<ISegmentPreview>(),
            profiles,
            _dispatcher,
            new SyncBus());
    }

    public void Dispose() => _vm.Dispose();

    [Fact]
    public async Task OpeningAFile_appliesThePickedPath_onTheUiDispatcher()
    {
        _vm.OpenFileInteraction.RegisterHandler(ctx => ctx.SetOutput("/music/side-a.flac"));

        await Execute(_vm.OpenFileCommand);

        Assert.Equal(string.Empty, _vm.FilePath);
        _dispatcher.RunQueued();
        Assert.Equal("/music/side-a.flac", _vm.FilePath);
    }

    [Fact]
    public async Task ChoosingAnOutputFolder_appliesIt_onTheUiDispatcher()
    {
        _vm.SelectOutputFolderInteraction.RegisterHandler(ctx => ctx.SetOutput("/exports"));

        await Execute(_vm.SelectOutputFolderCommand);

        Assert.Equal(string.Empty, _vm.OutputFolder);
        _dispatcher.RunQueued();
        Assert.Equal("/exports", _vm.OutputFolder);
    }

    private static async Task Execute(ICommand command) =>
        await ((ReactiveCommand<Unit, string?>)command).Execute();

    // Holds posted work until the test runs it, so a write that skipped the dispatcher is visible.
    private sealed class QueuedDispatcher : IDispatcher
    {
        private readonly Queue<Action> _queue = new();

        public bool CheckAccess() => false;

        public void VerifyAccess()
        {
        }

        public void Post(Action action, DispatcherPriority priority = default) => _queue.Enqueue(action);

        public void RunQueued()
        {
            while (_queue.TryDequeue(out var action))
            {
                action();
            }
        }
    }
}

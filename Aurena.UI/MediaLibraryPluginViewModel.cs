// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Reactive;
using Aurena.Core;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Avalonia.Threading;
using ReactiveUI;

namespace Aurena.UI;

/// <summary>
///     A media <b>library</b> tab: one backed by a media pool and the shared <c>LibraryEmptyState</c>
///     page (albums, retro modules, podcasts). It owns the plumbing every such tab repeated verbatim —
///     the pool-presence flag, its refresh, the "open Media Pools" command, and the loading gate — so a
///     concrete tab only wires its own content load. Tabs that are <i>not</i> pool-backed libraries (the
///     hubs, jukebox, ripper, track splitter) derive from <see cref="MediaPluginViewModel" /> directly and
///     carry none of this.
/// </summary>
public abstract class MediaLibraryPluginViewModel : MediaPluginViewModel
{
    protected MediaLibraryPluginViewModel(
        IMediaPoolService mediaPoolService,
        IMemoryMessageBus messageBus,
        IDispatcher? dispatcher = null)
        : base(dispatcher, messageBus)
    {
        MediaPoolService = mediaPoolService;

        // Every library tab's empty state points the user at the Media Pools editor.
        OpenMediaPoolsCommand = ReactiveCommand.Create(() =>
            messageBus.Publish(new OpenEditorRequestedEvent("MediaPools")));

        // The pool set changing anywhere re-evaluates whether this tab has a pool to work with.
        SubscribeAsync<MediaPoolsChangedEvent>(_ => RefreshHasMediaPoolAsync());
    }

    /// <summary>The pool service, exposed for subclasses that resolve pools for their own operations.</summary>
    protected IMediaPoolService MediaPoolService { get; }

    // True from construction until this tab's first library load resolves. The library grids populate a
    // beat after the tab is shown (the load is async), so the shared empty-state page binds its Loading to
    // this and stays collapsed until the load settles — otherwise its "create a pool" / "scan your pools"
    // prompts flash over a library that is merely still loading. Each tab clears it once its own initial
    // results arrive. (Named for the library load specifically, distinct from a tab's own IsLoading such
    // as the CD ripper's disc-reading spinner.)
    public bool IsLibraryLoading
    {
        get;
        protected set => this.RaiseAndSetIfChanged(ref field, value);
    } = true;

    // Drives the shared empty page: without a media pool the tab points the user at the Media Pools
    // editor instead of inviting a (futile) scan.
    public bool HasMediaPool
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public ReactiveCommand<Unit, Unit> OpenMediaPoolsCommand { get; }

    // Re-reads whether any media pool exists and republishes HasMediaPool on the UI thread. Runs
    // automatically when the pool set changes; a subclass also calls it from its InitialiseAsync.
    protected async Task RefreshHasMediaPoolAsync()
    {
        var pools = await MediaPoolService.GetAllAsync();
        await RunOnUi(() => HasMediaPool = pools.Count > 0);
    }
}
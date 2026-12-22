// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Aurena.UI;
using Aurena.UI.Icons;
using Aurena.UI.TrackList;
using IconPacks.Avalonia.PhosphorIcons;

namespace AudioTransformation.Plugin.TrackSplitter;

internal class ExtractTracksAction(
    TrackSplitterViewModel splitterViewModel,
    IMediaPoolService mediaPoolService,
    IMemoryMessageBus messageBus) : ITrackContextAction
{
    public string Label => "Extract Tracks";

    public IconDescriptor? IconKind => PackIconPhosphorIconsKind.Scissors;

    // A tool, below navigation and above the reveal utility.
    public int Order => 40;

    public bool CanExecute(TrackActionContext context)
    {
        var path = mediaPoolService.ResolvePath(context.Track);
        return !string.IsNullOrEmpty(path) && File.Exists(path);
    }

    public void Execute(TrackActionContext context)
    {
        splitterViewModel.LoadFile(mediaPoolService.ResolvePath(context.Track));
        messageBus.Publish(new RequestPluginTabChangeEvent("TrackSplitter"));
    }
}
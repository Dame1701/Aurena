// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core;
using Aurena.Core.Abstractions;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Aurena.UI;

namespace AudioTransformation.Plugin.TrackSplitter;

internal class ExtractTracksAction(
    TrackSplitterViewModel splitterViewModel,
    IMediaPoolService mediaPoolService,
    IMemoryMessageBus messageBus) : ITrackContextAction
{
    public string Label => "Extract Tracks";

    public bool CanExecute(ITrack track)
    {
        var path = mediaPoolService.ResolvePath(track);
        return !string.IsNullOrEmpty(path) && File.Exists(path);
    }

    public void Execute(ITrack track)
    {
        splitterViewModel.LoadFile(mediaPoolService.ResolvePath(track));
        messageBus.Publish(new RequestPluginTabChangeEvent("TrackSplitter"));
    }
}
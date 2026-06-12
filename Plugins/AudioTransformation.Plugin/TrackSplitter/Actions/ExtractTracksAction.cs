// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core;
using Audora.Core.Abstractions;
using Audora.Core.Events;
using Audora.Core.MessageBus;
using Audora.UI;

namespace AudioTransformation.Plugin.TrackSplitter.Actions;

internal class ExtractTracksAction : ITrackContextAction
{
    private readonly IMediaPoolService _mediaPoolService;
    private readonly IMemoryMessageBus _messageBus;
    private readonly TrackSplitterViewModel _splitterViewModel;

    public ExtractTracksAction(
        TrackSplitterViewModel splitterViewModel,
        IMediaPoolService mediaPoolService,
        IMemoryMessageBus messageBus)
    {
        _splitterViewModel = splitterViewModel;
        _mediaPoolService = mediaPoolService;
        _messageBus = messageBus;
    }

    public string Label => "Extract Tracks";

    public bool CanExecute(ITrack track)
    {
        var path = _mediaPoolService.ResolvePath(track);
        return !string.IsNullOrEmpty(path) && File.Exists(path);
    }

    public void Execute(ITrack track)
    {
        _splitterViewModel.LoadFile(_mediaPoolService.ResolvePath(track));
        _messageBus.Publish(new RequestPluginTabChangeEvent("TrackSplitter"));
    }
}
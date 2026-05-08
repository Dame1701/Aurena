// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.Abstractions;
using Audora.Core.Events;
using Audora.Core.MessageBus;
using Audora.UI;
using Ripper.Plugin.TrackSplitter.UI;

namespace Ripper.Plugin.TrackSplitter.Actions;

public class ExtractTracksAction : ITrackContextAction
{
    private readonly IMemoryMessageBus _messageBus;
    private readonly TrackSplitterViewModel _splitterViewModel;

    public ExtractTracksAction(TrackSplitterViewModel splitterViewModel, IMemoryMessageBus messageBus)
    {
        _splitterViewModel = splitterViewModel;
        _messageBus = messageBus;
    }

    public string Label => "Extract Tracks";

    public bool CanExecute(ITrack track)
    {
        return !string.IsNullOrEmpty(track.FilePath) && File.Exists(track.FilePath);
    }

    public void Execute(ITrack track)
    {
        _splitterViewModel.LoadFile(track.FilePath);
        _messageBus.Publish(new RequestPluginTabChangeEvent("TrackSplitter"));
    }
}
// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.Models;
using Audora.UI;
using Ripper.Plugin.TrackSplitter.UI;

namespace Ripper.Plugin.TrackSplitter.Actions;

public class ExtractTracksAction : ITrackContextAction
{
    private readonly TrackSplitterViewModel _splitterViewModel;

    public ExtractTracksAction(TrackSplitterViewModel splitterViewModel)
    {
        _splitterViewModel = splitterViewModel;
    }

    public string Label => "Extract Tracks";

    public bool CanExecute(Track track) =>
        !string.IsNullOrEmpty(track.FilePath) && File.Exists(track.FilePath);

    public void Execute(Track track)
    {
        _splitterViewModel.LoadFile(track.FilePath);
        _splitterViewModel.OpenWindowCommand.Execute(null);
    }
}

// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.Abstractions;

namespace Audora.UI;

public interface ITrackContextAction
{
    string Label { get; }
    bool CanExecute(ITrack track);
    void Execute(ITrack track);
}
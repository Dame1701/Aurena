// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.Abstractions;

namespace Aurena.UI;

public interface ITrackContextAction
{
    string Label { get; }
    bool CanExecute(ITrack track);
    void Execute(ITrack track);
}
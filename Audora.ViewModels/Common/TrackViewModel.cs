// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.Models;
using ReactiveUI;

namespace Audora.ViewModels.Common;

public class TrackViewModel(Track track) : ReactiveObject
{
    public Track Track { get; } = track;
}
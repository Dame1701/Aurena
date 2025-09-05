// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.Models;

namespace Audora.Core;

public interface ITrackStore
{
    ITrackCollection GetItem(Guid id);
}
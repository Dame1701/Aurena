// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------


namespace Aurena.Core.Events;

public sealed record EqualiserBandChangedEvent(int BandIndex, double Gain) : AppEvent, IIntegrationEvent;
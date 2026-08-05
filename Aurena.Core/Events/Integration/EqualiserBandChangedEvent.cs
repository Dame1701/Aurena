// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
namespace Aurena.Core.Events;

public sealed record EqualiserBandChangedEvent(int BandIndex, double Gain) : AppEvent, IIntegrationEvent;
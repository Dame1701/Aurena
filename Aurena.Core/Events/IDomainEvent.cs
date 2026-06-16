// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Aurena.Core.Events;

/// <summary>
///     Marks an <see cref="AppEvent" /> as a <b>domain event</b>: published and consumed entirely
///     within a single module/assembly. Domain events are <c>internal</c> to their module and live in
///     that module's <c>Events/</c> folder. A module must never subscribe to another module's domain
///     events — only its <see cref="IIntegrationEvent" />s.
/// </summary>
public interface IDomainEvent;

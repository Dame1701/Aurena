// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Core.Events;

/// <summary>
///     Marks an <see cref="AppEvent" /> as an <b>integration event</b>: a cross-module (or
///     host-coordinated) contract. Integration events are <c>public</c>, live in
///     <c>Aurena.Core/Events/Integration/</c>, and must be deeply immutable — carry IDs / value-type
///     DTOs / enums / primitives only, never a mutable domain aggregate or live EF entity.
/// </summary>
public interface IIntegrationEvent;
// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Core.Events;

/// <summary>
///     Marks an <see cref="AppEvent" /> as a <b>command</b> — a request to <i>do</i> something, with a
///     single intended owner that acts on it (the result, if any, comes back as a separate
///     notification event). This is orthogonal to the domain/integration scope markers: a command is
///     still also an <see cref="IDomainEvent" /> or <see cref="IIntegrationEvent" />.
///     <para>
///         Notifications are the default and carry no marker: anything announcing a fact that already
///         happened (past tense — <c>…Added</c>, <c>…Changed</c>, <c>…Completed</c>) is a notification,
///         not a command. Only an imperative request-to-act gets <see cref="IAppCommand" />.
///     </para>
/// </summary>
public interface IAppCommand;
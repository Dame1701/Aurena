// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Workflow.Abstractions;

/// <summary>
///     Marker for a node's <b>typed parameter template</b> — one immutable record per node kind, defined in the
///     owning plugin (e.g. <c>WriteTagsNodeParameters(AlbumId AlbumId)</c>). It is the persisted, typed shape of
///     everything a node needs to (re-)run cold: small serialisable primitives and typed ids, never a domain
///     object graph (the node re-derives rich inputs like an <see cref="IFileCollectionDescriptor" /> at run
///     time, which is what makes idempotent replay work — §7, §11).
///     <para>
///         The engine treats a template opaquely: it serialises it to JSON at submission and hands the JSON back
///         to the node's <see cref="WorkflowNode{TParameters}" /> base at run/recovery, which rehydrates the
///         concrete type. The engine never references a concrete template, so it stays domain-agnostic (§5, §6).
///         Templates must be JSON-round-trippable — typed ids qualify via the <c>[PrefixedGuidId]</c> converter.
///     </para>
/// </summary>
public interface IWorkflowNodeParameters;
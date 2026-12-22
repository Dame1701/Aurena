// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Workflow.Abstractions;

/// <summary>
///     How a domain object (an album, a retro collection) presents its file set and target layout to the
///     engine's generic file-copy/move node. Domain plugins implement it; the copy node consumes it — the
///     dependency runs domain-plugin → contract, never copy-node → Album (§7). Resolution is a method, not a
///     property, because the file set + target paths are computed <b>at execution time</b> (§5.1 step 1) — a
///     rename knows its new folder only when the node runs — and may touch the DB or disk.
/// </summary>
public interface IFileCollectionDescriptor
{
    ValueTask<IReadOnlyList<WorkflowFileMapping>> ResolveAsync(CancellationToken cancellationToken);
}

/// <summary>One file's source and its intended destination, both absolute paths.</summary>
/// <param name="SourcePath">The current absolute path of the file.</param>
/// <param name="DestinationPath">The absolute path the copy/move node must land it at.</param>
public readonly record struct WorkflowFileMapping(string SourcePath, string DestinationPath);
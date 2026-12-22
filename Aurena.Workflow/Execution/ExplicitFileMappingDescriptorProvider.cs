// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.Immutable;
using System.Text.Json;
using Aurena.Workflow.Abstractions;

namespace Aurena.Workflow.Execution;

/// <summary>
///     Supplies the generic copy node with a file list the submitter already knew — the payload <i>is</i> the
///     mappings, so resolving is a deserialise.
///     <para>
///         Every other descriptor re-derives its file set at run time (§7), which is what keeps a copy
///         idempotent when the world may have moved on. This one deliberately does the opposite, for callers
///         whose list must <b>not</b> drift: collection export (§12.6) copies what the user saw in the dialog,
///         so a track added to a playlist between submit and run is not silently swept in. Freezing the list
///         costs nothing in idempotency — the copy node still verifies and skips per file.
///     </para>
///     <para>
///         It lives in the engine rather than a plugin because it names no domain type at all; it is the
///         degenerate descriptor, useful to any submitter that has already resolved its own files.
///     </para>
/// </summary>
internal sealed class ExplicitFileMappingDescriptorProvider : IFileCollectionDescriptorProvider
{
    public string Key => ExplicitFileMappingPayload.DescriptorKey;

    public IFileCollectionDescriptor Create(string payloadJson)
    {
        var payload = JsonSerializer.Deserialize<ExplicitFileMappingPayload>(payloadJson)
                      ?? throw new InvalidOperationException(
                          $"'{payloadJson}' is not a valid explicit file-mapping payload.");

        return new ExplicitFileMappingDescriptor(payload.Files);
    }

    private sealed class ExplicitFileMappingDescriptor(ImmutableArray<WorkflowFileMapping> files)
        : IFileCollectionDescriptor
    {
        public ValueTask<IReadOnlyList<WorkflowFileMapping>> ResolveAsync(CancellationToken cancellationToken) =>
            ValueTask.FromResult<IReadOnlyList<WorkflowFileMapping>>(files);
    }
}
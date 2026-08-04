// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Workflow.Abstractions;
using Microsoft.Extensions.Logging;

namespace Aurena.Workflow.Execution;

/// <summary>
///     The domain-agnostic file-copy/move node (§6): it copies a set of source→destination files described by an
///     <see cref="IFileCollectionDescriptor" />, which a plugin supplies via an
///     <see cref="IFileCollectionDescriptorProvider" /> named in the node's parameters. It never references a
///     domain type — the album (or any producer) presents its file set through the descriptor contract.
///     <para>
///         <b>Idempotent, at two granularities (§5.1/§7).</b> Between files: a re-run skips files already
///         present-and-verified at the destination and re-copies only the missing ones. Within a file (at or
///         above <see cref="WorkflowEngineOptions.ResumableCopyThreshold" />): the copy streams into a temp
///         <c>.part</c> file with periodic durable flushes, so an interrupted transfer <b>resumes</b> from the
///         last verified byte rather than restarting — the resume point is re-verified against the source, never
///         merely trusted, which keeps it correct across every filesystem (a torn tail is truncated and redone).
///         Each file is published to its final name by an <b>atomic rename</b> within the same directory, so a
///         half-copied file is never visible as complete.
///     </para>
///     Progress is reported at byte granularity while a large file streams (an advisory fraction + a "name ·
///     45 MB / 120 MB" message), so the Workflows tab shows a live bar for a big transfer. A file it cannot copy
///     makes the node <c>Failed</c> (the engine retries, skipping the done files), then <c>Faulted</c> at the ceiling.
/// </summary>
/// <summary>Identity for the engine's generic file-copy node — its name (from the public params) + display.</summary>
internal sealed class FileCopyNodeIdentity() : NodeIdentity(
    FileCopyNodeParameters.NodeName,
    new WorkflowNodeDisplay("Copy files", "Copy the collection's files to their destination", "Copy"));

internal sealed class FileCopyNode(
    IEnumerable<IFileCollectionDescriptorProvider> providers,
    WorkflowEngineOptions options,
    ILogger<FileCopyNode> logger) : WorkflowNode<FileCopyNodeIdentity, FileCopyNodeParameters>
{
    private const int ChunkSize = 1 << 20; // 1 MiB read/write buffer.
    private const long FlushInterval = 8L << 20; // Fsync every 8 MiB — bounds the re-work an interruption costs.

    public override async Task<WorkflowOutcome> StartAsync(
        IWorkflowNodeContext context, CancellationToken cancellationToken)
    {
        var provider = providers.FirstOrDefault(p => p.Key == Parameters.DescriptorKey);
        if (provider is null)
        {
            // The plugin that supplies this descriptor kind is gone — the copy can never resolve, so fault.
            logger.LogError("No file-collection descriptor provider for '{Key}'; faulting", Parameters.DescriptorKey);
            return WorkflowOutcome.Faulted;
        }

        var mappings = await provider.Create(Parameters.PayloadJson).ResolveAsync(cancellationToken);

        for (var i = 0; i < mappings.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var mapping = mappings[i];
            var name = Path.GetFileName(mapping.SourcePath);
            var fileIndex = i; // captured for the byte-progress callback

            CopyIfNeeded(mapping.SourcePath, mapping.DestinationPath, cancellationToken,
                (copied, total) => context.ReportProgress(FileProgress(fileIndex, mappings.Count, name, copied, total)));

            context.ReportProgress(WorkflowNodeProgress.ForItems(i + 1, mappings.Count, name));
        }

        return WorkflowOutcome.Succeeded;
    }

    private void CopyIfNeeded(
        string source, string destination, CancellationToken cancellationToken, Action<long, long> onProgress)
    {
        var sourceInfo = new FileInfo(source);
        var destInfo = new FileInfo(destination);
        // The temp file each copy streams into sits in the destination's own directory, so the final rename
        // stays within one volume (where rename is atomic on every real filesystem).
        var partPath = destination + WorkflowPartFile.Suffix;

        // Already fully copied — the final file only ever appears via a completed atomic publish — so skip, and
        // tidy any stray .part left by an earlier interrupted attempt.
        if (destInfo.Exists && sourceInfo.Exists && destInfo.Length == sourceInfo.Length)
        {
            TryDelete(partPath);
            return;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);

        // The workflow may override the streaming threshold per copy (0 = always stream, e.g. network targets).
        var threshold = Parameters.ResumableCopyThreshold ?? options.ResumableCopyThreshold;
        if (sourceInfo.Length < threshold)
        {
            // Small file: a whole-file copy into the temp (overwriting any partial) — no resume needed.
            File.Copy(source, partPath, overwrite: true);
        }
        else
        {
            ResumableStreamCopy(source, partPath, cancellationToken, onProgress);
        }

        // Publish atomically: the rename replaces the destination in one step, within the same volume.
        File.Move(partPath, destination, overwrite: true);
    }

    // Stream source → part, resuming from the last byte of the part that still matches the source, reporting
    // bytes-copied as it goes. The resume point is verified (not trusted), and any bytes past it are truncated,
    // so a torn/partial tail from a crash is corrected rather than kept.
    private static void ResumableStreamCopy(
        string source, string partPath, CancellationToken cancellationToken, Action<long, long> onProgress)
    {
        var resumeFrom = File.Exists(partPath) ? VerifiedPrefixLength(source, partPath) : 0;

        using var src = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read);
        using var dst = new FileStream(partPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);

        var total = src.Length;
        dst.SetLength(resumeFrom); // drop any unverified tail beyond the resume point
        src.Position = resumeFrom;
        dst.Position = resumeFrom;
        onProgress(resumeFrom, total); // jump the bar straight to the resumed position

        var buffer = new byte[ChunkSize];
        var sinceFlush = 0L;
        int read;
        while ((read = src.Read(buffer, 0, buffer.Length)) > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            dst.Write(buffer, 0, read);
            sinceFlush += read;
            if (sinceFlush >= FlushInterval)
            {
                dst.Flush(flushToDisk: true);
                sinceFlush = 0;
            }

            onProgress(dst.Position, total);
        }

        dst.Flush(flushToDisk: true);
    }

    // The advisory node progress for the file currently copying: the node's overall fraction (finished files
    // plus this file's byte fraction) and a human-readable "name · copied / total" line. The engine throttles
    // these, so reporting every chunk is safe.
    private static WorkflowNodeProgress FileProgress(
        int fileIndex, int fileCount, string name, long copiedBytes, long totalBytes)
    {
        var withinFile = totalBytes <= 0 ? 1d : Math.Clamp((double)copiedBytes / totalBytes, 0d, 1d);
        var fraction = fileCount <= 0 ? 0d : (fileIndex + withinFile) / fileCount;
        return new WorkflowNodeProgress(
            fraction, fileIndex, fileCount, $"{name} · {FormatBytes(copiedBytes)} / {FormatBytes(totalBytes)}");
    }

    private static string FormatBytes(long bytes)
    {
        string[] units = ["B", "KB", "MB", "GB", "TB"];
        double value = bytes;
        var unit = 0;
        while (value >= 1024 && unit < units.Length - 1)
        {
            value /= 1024;
            unit++;
        }

        return unit == 0 ? $"{bytes} B" : $"{value:0.#} {units[unit]}";
    }

    // The number of leading bytes of the part that match the source — the safe resume offset. Comparing the
    // bytes (rather than trusting the part's length) is what makes resume correct regardless of the filesystem's
    // crash-durability guarantees.
    private static long VerifiedPrefixLength(string source, string partPath)
    {
        using var src = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read);
        using var part = new FileStream(partPath, FileMode.Open, FileAccess.Read, FileShare.Read);

        var a = new byte[ChunkSize];
        var b = new byte[ChunkSize];
        var matched = 0L;

        while (true)
        {
            var na = ReadFully(src, a);
            var nb = ReadFully(part, b);
            var common = Math.Min(na, nb);
            if (common == 0)
            {
                return matched;
            }

            for (var i = 0; i < common; i++)
            {
                if (a[i] != b[i])
                {
                    return matched + i;
                }
            }

            matched += common;

            // Reached the end of either file with everything so far matching: the matched prefix is the answer
            // (any extra tail on the part is dropped by the caller's SetLength).
            if (na < a.Length || nb < b.Length)
            {
                return matched;
            }
        }
    }

    // Read until the buffer is full or the stream ends, so a short read from a network stream isn't mistaken
    // for end-of-file.
    private static int ReadFully(Stream stream, byte[] buffer)
    {
        var total = 0;
        int read;
        while (total < buffer.Length && (read = stream.Read(buffer, total, buffer.Length - total)) > 0)
        {
            total += read;
        }

        return total;
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch
        {
            // A stray temp file is harmless; never fail a copy over cleanup.
        }
    }
}

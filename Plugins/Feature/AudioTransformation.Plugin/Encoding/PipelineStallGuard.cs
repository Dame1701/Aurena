// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace AudioTransformation.Plugin.Encoding;

/// <summary>
///     Decides when a GStreamer pipeline we are pumping has stopped making progress and is never going to
///     resume, so the loop driving it can stop waiting.
/// </summary>
/// <remarks>
///     <para>
///         The pump loops poll for end-of-stream or an error and do nothing else, which leaves a third
///         outcome unhandled: a pipeline that posts <i>neither</i>. On 2026-09-28 a CI run spent 57 minutes
///         in exactly that state — the test step went silent 51 seconds in and the job was cancelled at the
///         hour, having produced not one line in between. The same wedge in the app hangs a rip or an export
///         with no way out but killing the process.
///     </para>
///     <para>
///         The bound has to be a <i>stall</i> timeout, not a total one: a long file legitimately takes a long
///         time, and a flat deadline would kill honest work. So the clock is reset by each piece of real
///         progress — an encoded buffer pulled from the sink, or the pipeline's own position moving — and
///         only quiet counts against the patience.
///     </para>
/// </remarks>
internal sealed class PipelineStallGuard(TimeSpan patience, TimeProvider clock)
{
    // How long a pipeline may make no progress at all before we stop waiting on it. Generous on purpose: a
    // big file on a cold cache can take a while to pre-roll, and this must never cut short honest work — it
    // only has to be finite. The tests shorten it to keep themselves quick.
    internal static readonly TimeSpan DefaultPatience = TimeSpan.FromSeconds(60);

    private DateTimeOffset _lastProgress = clock.GetUtcNow();

    /// <summary>A guard whose clock starts now, with the production patience unless a test supplies its own.</summary>
    public static PipelineStallGuard Start(TimeSpan? patience = null, TimeProvider? clock = null) =>
        new(patience ?? DefaultPatience, clock ?? TimeProvider.System);

    public TimeSpan Patience => patience;

    /// <summary>True once nothing has progressed for <see cref="Patience" />.</summary>
    public bool HasStalled => clock.GetUtcNow() - _lastProgress >= patience;

    /// <summary>Records that the pipeline did something, which restarts the patience.</summary>
    public void Progressed() => _lastProgress = clock.GetUtcNow();
}

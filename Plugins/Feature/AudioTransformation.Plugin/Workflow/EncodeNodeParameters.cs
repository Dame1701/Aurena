// --------------------------------------------------------------
//  Copyright (c) 2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.Immutable;
using Aurena.Workflow.Abstractions;

namespace AudioTransformation.Plugin.Workflow;

/// <summary>
///     Template for the <c>encode</c> node: the source→destination files to produce, and the encoding profile
///     to transcode them with. Each destination already carries the profile's extension — the submitter sets
///     it, because there is no inter-node blackboard for the node to hand one back through. The list is small
///     (a collection's worth of tracks) so it lives directly in the persisted parameters.
///     <para>
///         Internal, and beside its node: both submitters — the CD rip and the collection export — live in
///         this plugin. It used to sit in <c>Aurena.Workflow.Abstractions</c> so export could reach it from
///         <c>Aurena.UI</c>, which is precisely the drift §17.1 catalogues: a plugin's node parameters in the
///         engine's shared surface. Export moving here (§17.4) is what let it come home.
///     </para>
/// </summary>
/// <param name="DeleteSourcesAfterEncode">
///     Whether each source is scratch that should be reclaimed as soon as it has been encoded. True for a CD
///     rip, whose sources are whole-CD temp WAVs nothing else will ever want; false — the default — for an
///     export, whose sources <b>are the user's library</b>. Declared by the submitter rather than inferred,
///     because the consequence of guessing wrong is deleting someone's music.
/// </param>
internal sealed record EncodeNodeParameters(
    ImmutableArray<WorkflowFileMapping> Files,
    Guid ProfileId,
    bool DeleteSourcesAfterEncode = false) : IWorkflowNodeParameters
{
    /// <summary>The logical name <c>AudioTransformation.Plugin</c> registers the encode node under.</summary>
    public const string NodeName = "encode";
}

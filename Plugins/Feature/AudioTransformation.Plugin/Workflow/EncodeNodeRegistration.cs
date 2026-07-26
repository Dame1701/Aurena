// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using AudioTransformation.Plugin.Encoding;
using Aurena.Workflow.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace AudioTransformation.Plugin.Workflow;

/// <summary>Contributes the <c>encode</c> node to the engine's registry at boot (§7).</summary>
internal sealed class EncodeNodeRegistration : IWorkflowNodeRegistration
{
    public void Register(IWorkflowNodeRegistry registry) =>
        registry.Register(
            EncodeNodeParameters.NodeName,
            new WorkflowNodeDisplay(
                "Encode",
                // Deliberately not "the ripped audio" — export submits this same node (§12.6).
                "Encode the audio to the chosen format",
                "WaveSine"),
            sp => new EncodeNode(
                sp.GetRequiredService<IAudioEncoder>(),
                sp.GetRequiredService<IEncodingProfileService>(),
                sp.GetRequiredService<ILogger<EncodeNode>>()));
}

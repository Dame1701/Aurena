// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Aurena.Core;

/// <summary>
///     A natural-language assistant that turns a user prompt into actions on Aurena. Implemented by the
///     optional Assistant plugin (which runs the local LLM + MCP agent loop); the host resolves it
///     optionally, so the mini player shows its AI prompt only when an implementation is present and is
///     otherwise just a compact transport. Kept here in Core, free of the LLM/MCP detail, so the host UI
///     depends on the capability, not the plugin.
/// </summary>
public interface IAssistantAgent
{
    /// <summary>
    ///     Runs one request to completion: sends the prompt to the model, executes whatever tools it
    ///     calls, and returns the assistant's final reply. Intermediate steps (e.g. which tool ran) are
    ///     reported through <paramref name="progress" /> so the UI can show live feedback.
    /// </summary>
    Task<string> AskAsync(string prompt, IProgress<string>? progress = null, CancellationToken ct = default);
}

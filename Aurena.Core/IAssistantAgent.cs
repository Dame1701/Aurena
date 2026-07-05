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

    /// <summary>
    ///     How many turns of context (the current prompt plus prior ones) the assistant remembers between
    ///     prompts. 1 disables memory (a cold start each time); higher remembers more at some latency and
    ///     memory cost. Settable so the user can tune it.
    /// </summary>
    int HistoryTurns { get; set; }

    /// <summary>The tool calls issued to Aurena for the most recent prompt — what the model actually ran.</summary>
    IReadOnlyList<AssistantCommand> LastCommands { get; }

    /// <summary>The remembered user/assistant conversation, oldest first.</summary>
    IReadOnlyList<AssistantMessage> History { get; }

    /// <summary>Forgets the conversation so far (the assistant stays ready; only its memory is cleared).</summary>
    void ResetConversation();
}

/// <summary>One tool call the assistant issued: the tool name, its JSON arguments, and its result text.</summary>
public readonly record struct AssistantCommand(string Tool, string Arguments, string? Result);

/// <summary>One line of remembered conversation. <see cref="Role" /> is "user" or "assistant".</summary>
public readonly record struct AssistantMessage(string Role, string Text);

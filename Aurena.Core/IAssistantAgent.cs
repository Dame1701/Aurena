// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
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
    ///     Whether the assistant is currently switched on (its master switch in Settings → Assistant (MCP)).
    ///     While false the MCP server is down and prompts are refused, so the host hides the mini player's AI
    ///     lane rather than offering an input that cannot act. Toggled live from the settings editor.
    /// </summary>
    bool IsEnabled { get; }

    /// <summary>The tool calls issued to Aurena for the most recent prompt — what the model actually ran.</summary>
    IReadOnlyList<AssistantCommand> LastCommands { get; }

    /// <summary>The remembered user/assistant conversation, oldest first.</summary>
    IReadOnlyList<AssistantMessage> History { get; }

    /// <summary>Raised when <see cref="IsEnabled" /> changes, so the host can show/hide the AI lane live.</summary>
    event EventHandler? EnabledChanged;
    /// <summary>
    ///     Runs one request to completion: sends the prompt to the model, executes whatever tools it
    ///     calls, and returns the assistant's final reply. Intermediate steps (e.g. which tool ran) are
    ///     reported through <paramref name="progress" /> so the UI can show live feedback.
    /// </summary>
    Task<string> AskAsync(string prompt, IProgress<string>? progress = null, CancellationToken ct = default);

    /// <summary>Forgets the conversation so far (the assistant stays ready; only its memory is cleared).</summary>
    void ResetConversation();
}

/// <summary>
///     One tool call the assistant issued: the tool name, its JSON arguments, the result text, and the
///     tool's own description of what it does (for showing the user what the action means).
/// </summary>
public readonly record struct AssistantCommand(string Tool, string Arguments, string? Result, string Description)
{

    // Longest one-line label kept beside the tool name; the rest lives in the tooltip.
    private const int MaxSummaryLength = 48;
    // Where a full description reads as several sentences, the first clause is a good one-line summary.
    private static readonly string[] ClauseSeparators = [". ", " — ", ": "];

    /// <summary>True when a description is present, so the UI can omit an empty "()" otherwise.</summary>
    public bool HasDescription => !string.IsNullOrWhiteSpace(Description);

    /// <summary>
    ///     True when the tool returned output text, so the UI can show the outcome line beneath the call.
    ///     This is what the tool actually reported back (e.g. "Playing … from …" or "No music found for …"),
    ///     the piece that tells the user whether the call did anything.
    /// </summary>
    public bool HasResult => !string.IsNullOrWhiteSpace(Result);

    /// <summary>
    ///     A one-line summary for display beside the tool name (the full <see cref="Description" /> goes in a
    ///     tooltip): the first clause, capped in length so it stays on one line.
    /// </summary>
    public string ShortDescription
    {
        get
        {
            if (!HasDescription)
            {
                return string.Empty;
            }

            var text = Description.Trim();
            var cut = text.Length;
            foreach (var separator in ClauseSeparators)
            {
                var index = text.IndexOf(separator, StringComparison.Ordinal);
                if (index >= 0 && index < cut)
                {
                    cut = index;
                }
            }

            var clause = text[..cut].TrimEnd('.', ' ');
            return clause.Length <= MaxSummaryLength ? clause : clause[..MaxSummaryLength].TrimEnd() + "…";
        }
    }
}

/// <summary>One line of remembered conversation. <see cref="Role" /> is "user" or "assistant".</summary>
public readonly record struct AssistantMessage(string Role, string Text)
{
    /// <summary>True for the assistant's own replies, so the UI can render them more quietly than the user's.</summary>
    public bool IsAssistant => string.Equals(Role, "assistant", StringComparison.OrdinalIgnoreCase);
}
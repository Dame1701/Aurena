// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Text.Json.Nodes;

namespace Assistant.Core;

// The running chat history for one assistant session: the system prompt followed by the user / assistant /
// tool messages of each turn, in the exact JSON shape the model is sent. Owning it here (rather than
// rebuilding a fresh list per prompt, as the loop used to) is what lets a follow-up like "play some more"
// see the previous turn. Bounded by a turn cap so the context — and the GPU's KV cache — can't grow without
// limit over a long session; the cap is adjustable at runtime.
//
// A "turn" is one user message and everything the model produced in reply to it (its assistant message plus
// any tool call/result messages). The system message is never trimmed.
public sealed class Conversation
{
    private readonly JsonArray _messages;
    private int _maxTurns;

    public Conversation(string systemPrompt, int maxTurns)
    {
        _maxTurns = Math.Max(1, maxTurns);
        _messages = [Message("system", systemPrompt)];
    }

    // How many user turns (the current one included) are kept in context. 1 = no memory of earlier prompts
    // (a cold start every time); higher remembers more but costs prefill time and KV-cache memory per turn.
    // Setting it trims immediately, so lowering it takes effect at once.
    public int MaxTurns
    {
        get => _maxTurns;
        set
        {
            _maxTurns = Math.Max(1, value);
            TrimToCap();
        }
    }

    // The live message array the loop sends to the model and appends replies to. Internal: mutation goes
    // through this class so trimming stays in one place.
    internal JsonArray Messages => _messages;

    internal void AddUser(string prompt) => _messages.Add(Message("user", prompt));

    internal void Add(JsonObject message) => _messages.Add(message);

    // Drops the oldest turns until only the most recent MaxTurns user turns remain (with the system message
    // always kept). Removing a user message also removes the assistant/tool messages that followed it,
    // because those sit between it and the next user message.
    internal void TrimToCap()
    {
        var userPositions = new List<int>();
        for (var i = 1; i < _messages.Count; i++)
        {
            if (RoleAt(i) == "user")
            {
                userPositions.Add(i);
            }
        }

        if (userPositions.Count <= _maxTurns)
        {
            return;
        }

        var firstKept = userPositions[userPositions.Count - _maxTurns];
        for (var i = firstKept - 1; i >= 1; i--)
        {
            _messages.RemoveAt(i);
        }
    }

    // Forgets the whole conversation, keeping only the system prompt — a fresh start.
    public void Clear()
    {
        for (var i = _messages.Count - 1; i >= 1; i--)
        {
            _messages.RemoveAt(i);
        }
    }

    // The user/assistant exchange for display, oldest first — the system prompt and the intermediate tool
    // messages are omitted (an assistant message that only carried tool calls has no text and is skipped).
    // A copied list, safe to read off any thread while a run mutates the live history.
    public IReadOnlyList<ConversationMessage> Snapshot()
    {
        var snapshot = new List<ConversationMessage>();
        for (var i = 1; i < _messages.Count; i++)
        {
            var role = RoleAt(i);
            if (role is not ("user" or "assistant"))
            {
                continue;
            }

            var text = _messages[i]?["content"]?.GetValue<string>();
            if (!string.IsNullOrWhiteSpace(text))
            {
                snapshot.Add(new ConversationMessage(role, text));
            }
        }

        return snapshot;
    }

    private string? RoleAt(int index) => _messages[index]?["role"]?.GetValue<string>();

    private static JsonObject Message(string role, string content) =>
        new() { ["role"] = role, ["content"] = content };
}

// One displayable line of history: who said it and what they said. Role is "user" or "assistant".
public readonly record struct ConversationMessage(string Role, string Text);

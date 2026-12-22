// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Text.Json.Nodes;
using Assistant.Plugin.Agent;

namespace Assistant.Plugin.Tests;

// The conversation-memory bookkeeping: what carries between prompts, how the turn cap trims old history,
// and what the display snapshot exposes. Pure list logic, no LLM or MCP involved.
public class ConversationTests
{
    [Fact]
    public void A_new_conversation_holds_only_the_system_prompt()
    {
        var conversation = new Conversation("SYSTEM", 6);

        Assert.Empty(conversation.Snapshot());
        Assert.Single(conversation.Messages);
    }

    [Fact]
    public void Snapshot_shows_user_and_assistant_text_and_skips_tool_and_toolcall_messages()
    {
        var conversation = new Conversation("SYSTEM", 6);
        AddTurn(conversation, "play jazz", "Playing jazz.");

        Assert.Equal(
            new[]
            {
                ("user", "play jazz"),
                ("assistant", "Playing jazz.")
            },
            conversation.Snapshot().Select(m => (m.Role, m.Text)));
    }

    [Fact]
    public void Trimming_keeps_only_the_last_N_turns()
    {
        var conversation = new Conversation("SYSTEM", 2);
        AddTurn(conversation, "one", "1");
        AddTurn(conversation, "two", "2");
        AddTurn(conversation, "three", "3");

        // Only the two most recent turns survive; the oldest is gone entirely.
        Assert.Equal(
            new[]
            {
                "two",
                "three"
            },
            conversation.Snapshot().Where(m => m.Role == "user").Select(m => m.Text));
    }

    [Fact]
    public void Trimming_a_turn_removes_its_assistant_and_tool_messages_too()
    {
        var conversation = new Conversation("SYSTEM", 1);
        AddTurn(conversation, "old", "old-reply");
        AddTurn(conversation, "new", "new-reply");

        // One turn = system + user + tool-call assistant + tool result + final assistant = 5 messages.
        Assert.Equal(5, conversation.Messages.Count);
        Assert.DoesNotContain("old", conversation.Messages.Select(m => m?.ToJsonString() ?? ""));
    }

    [Fact]
    public void Lowering_the_cap_trims_immediately()
    {
        var conversation = new Conversation("SYSTEM", 6);
        AddTurn(conversation, "one", "1");
        AddTurn(conversation, "two", "2");
        AddTurn(conversation, "three", "3");

        conversation.MaxTurns = 1;

        Assert.Equal(new[]
        {
            "three"
        }, conversation.Snapshot().Where(m => m.Role == "user").Select(m => m.Text));
    }

    [Fact]
    public void The_cap_is_never_below_one()
    {
        var conversation = new Conversation("SYSTEM", 0);
        Assert.Equal(1, conversation.MaxTurns);

        conversation.MaxTurns = -5;
        Assert.Equal(1, conversation.MaxTurns);
    }

    [Fact]
    public void Clear_forgets_everything_but_the_system_prompt()
    {
        var conversation = new Conversation("SYSTEM", 6);
        AddTurn(conversation, "one", "1");
        AddTurn(conversation, "two", "2");

        conversation.Clear();

        Assert.Empty(conversation.Snapshot());
        Assert.Single(conversation.Messages);
    }

    // Appends one full turn the way the loop does: the user prompt, the assistant's tool-calling message
    // (no text), the tool result, then the assistant's final text reply.
    private static void AddTurn(Conversation conversation, string userPrompt, string finalReply)
    {
        conversation.AddUser(userPrompt);
        conversation.Add(new JsonObject
        {
            ["role"] = "assistant",
            ["tool_calls"] = new JsonArray
            {
                new JsonObject
                {
                    ["function"] = new JsonObject
                    {
                        ["name"] = "play"
                    }
                }
            }
        });
        conversation.Add(new JsonObject
        {
            ["role"] = "tool",
            ["tool_name"] = "play",
            ["content"] = "Playing."
        });
        conversation.Add(new JsonObject
        {
            ["role"] = "assistant",
            ["content"] = finalReply
        });
        conversation.TrimToCap();
    }
}
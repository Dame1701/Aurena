// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Assistant.Plugin.Agent;

namespace Assistant.Plugin;

// The Assistant plugin's user-tunable settings, loaded from appsettings.json at startup and persisted back
// on Apply. Registered as a shared singleton: the parent container binds it and the MCP child container is
// handed the same instance, so a value changed in the settings editor is seen live by the discovery tools
// without rebuilding the MCP server.
internal sealed class AssistantSettings
{
    public const string SectionName = "Assistant.Plugin";

    // Master switch for the assistant. While false nothing starts or connects: the in-process MCP server
    // stays down, the agent refuses prompts without touching Ollama, and the settings editor makes no probe.
    // Off by default.
    public bool Enabled { get; set; } = false;

    // Base URL of the Ollama server that runs the agent's model. Read fresh on each turn (via the shared
    // singleton) so retargeting it here takes effect on the next prompt without rebuilding the loop.
    public string Endpoint { get; set; } = "http://localhost:11434/";

    // Ollama model tag the agent chats with (e.g. "qwen2.5:14b"). Must be a model that is pulled locally
    // and supports tool calling. Also read fresh per turn.
    public string Model { get; set; } = "qwen2.5:14b";

    // Upper bound on an ephemeral genre/artist queue (DiscoveryTools). A broad facet can match thousands of
    // tracks; the set is shuffled then capped to this for a varied, bounded listening session.
    public int TrackLimit { get; set; } = 50;

    // How many conversation turns the agent remembers before the oldest is dropped. 1 = cold start each
    // prompt; higher gives better follow-up understanding at some latency and memory cost.
    public int HistoryTurns { get; set; } = AgentLoop.DefaultHistoryTurns;
}
// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Assistant.Core;

namespace Assistant.Plugin;

// The Assistant plugin's user-tunable settings, loaded from appsettings.json at startup and persisted back
// on Apply. Registered as a shared singleton: the parent container binds it and the MCP child container is
// handed the same instance, so a value changed in the settings editor is seen live by the discovery tools
// without rebuilding the MCP server.
internal sealed class AssistantSettings
{
    public const string SectionName = "Assistant.Plugin";

    // Upper bound on an ephemeral genre/artist queue (DiscoveryTools). A broad facet can match thousands of
    // tracks; the set is shuffled then capped to this for a varied, bounded listening session.
    public int TrackLimit { get; set; } = 50;

    // How many conversation turns the agent remembers before the oldest is dropped. 1 = cold start each
    // prompt; higher gives better follow-up understanding at some latency and memory cost.
    public int HistoryTurns { get; set; } = AgentLoop.DefaultHistoryTurns;
}

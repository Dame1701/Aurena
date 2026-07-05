// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Assistant.Core;
using ModelContextProtocol.Client;

const string mcpEndpoint = "http://localhost:3900/";
const string ollamaEndpoint = "http://localhost:11434/";
const string model = "qwen2.5:14b";

Console.WriteLine("Aurena assistant (console) — Aurena and Ollama must be running.");

// The agent is an MCP client: it discovers Aurena's tools over the wire rather than hard-coding them,
// so it always reflects whatever the server exposes (and any other MCP client would see the same list).
Console.WriteLine($"Connecting to MCP server at {mcpEndpoint} …");
await using var mcp = await McpClient.CreateAsync(
    new HttpClientTransport(new HttpClientTransportOptions
    {
        Name = "Aurena",
        Endpoint = new Uri(mcpEndpoint)
    }));

var tools = await mcp.ListToolsAsync();
Console.WriteLine($"Discovered {tools.Count} tools: {string.Join(", ", tools.Select(t => t.Name))}");

using var http = new HttpClient
{
    BaseAddress = new Uri(ollamaEndpoint),
    Timeout = TimeSpan.FromMinutes(5)
};
var agent = new AgentLoop(new OllamaChatClient(http, model), mcp, tools);

Console.WriteLine($"Model: {model}. Type a request, or 'quit' to exit.");
while (true)
{
    Console.Write("\n> ");
    var prompt = Console.ReadLine();
    if (prompt is null || prompt.Trim() is "" or "quit" or "exit")
    {
        break;
    }

    // The conversation carries between prompts (so "play some more" works); 'reset' forgets it.
    if (prompt.Trim() is "reset" or "clear")
    {
        agent.ResetConversation();
        Console.WriteLine("(conversation reset)");
        continue;
    }

    try
    {
        // Print each tool call and its result so the user sees what ACTUALLY ran, not the model's
        // narration (execution transparency). ⚙ = the call as issued, ↳ = its output.
        var answer = await agent.RunAsync(prompt, PrintActivity);
        Console.WriteLine($"\n{answer}");
    }
    catch (Exception ex)
    {
        Console.WriteLine($"\n(error: {ex.Message})");
    }
}

return;

static void PrintActivity(ToolActivity activity)
{
    Console.WriteLine(
        activity.Result is null
            ? $"   ⚙ {activity.Tool}({activity.Arguments})"
            : $"   ↳ {Truncate(activity.Result)}");
}

static string Truncate(string text)
{
    return text.Length <= 200 ? text : text[..200] + "…";
}
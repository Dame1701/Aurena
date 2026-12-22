// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Core.Configuration;

public class AudioMuseSettings
{
    public const string SectionName = "AudioMuse";

    /// <summary>
    ///     Master switch for the AudioMuse integration. Nothing contacts AudioMuse — and the AI
    ///     playlist generator stays hidden — while this is false. Off by default.
    /// </summary>
    public bool Enabled { get; set; } = false;

    public string Url { get; set; } = string.Empty;

    public string ApiToken { get; set; } = string.Empty;

    /// <summary>
    ///     AI provider sent to AudioMuse in each request (OLLAMA, GEMINI, OPENAI, MISTRAL).
    ///     Leave empty to use AudioMuse's server-side default.
    /// </summary>
    public string AiProvider { get; set; } = string.Empty;

    /// <summary>
    ///     AI model sent to AudioMuse in each request (OLLAMA, GEMINI, OPENAI, MISTRAL).
    ///     Leave empty to use AudioMuse's server-side default.
    /// </summary>
    public string AiModel { get; set; } = string.Empty;

    /// <summary>
    ///     Ollama base URL passed to AudioMuse in each request to override its stored default.
    ///     Use the Docker service name when AudioMuse runs in Docker: http://ollama:11434
    /// </summary>
    public string OllamaServerUrl { get; set; } = string.Empty;
}
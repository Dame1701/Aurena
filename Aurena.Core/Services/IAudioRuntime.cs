// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Core.Services;

/// <summary>
///     Marks the initialised native audio backend (GStreamer). It carries no API surface of
///     its own: engines that build native pipelines take a dependency on it purely so the DI
///     container constructs — and therefore initialises — the runtime before the engine runs.
///     Plugins depend on this Core abstraction rather than the concrete runtime implementation.
/// </summary>
public interface IAudioRuntime;
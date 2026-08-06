// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
namespace Aurena.Core.Events;

// A request to deep-analyse the whole library's loudness. A command (IAppCommand): the host's loudness
// settings publishes it, and each source that can analyse its tracks subscribes and submits its own
// background workflow. Integration + cross-assembly, and deliberately payload-free — which tracks to
// enumerate is each contributing plugin's policy, not the requester's.
public sealed record AnalyseLibraryLoudnessRequestedEvent : AppEvent, IIntegrationEvent, IAppCommand;

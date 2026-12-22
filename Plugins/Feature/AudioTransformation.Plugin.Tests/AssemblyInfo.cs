// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -


// These tests drive real GStreamer pipelines, which share process-global native state (the plugin registry,
// the element factories, and — the reason this attribute exists — the process file-descriptor table).
// GStreamerPipelineDescriptorLeakTests measures descriptors before and after a run, so any other test opening
// a pipeline concurrently lands in that measurement and makes it read as a leak (or masks a real one).
// Collections run sequentially here; the whole assembly is well under a second either way.
[assembly: CollectionBehavior(DisableTestParallelization = true)]
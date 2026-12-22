// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -


// Some of these tests drive real GStreamer pipelines, which share process-global native state — including the
// process file-descriptor table. GStreamerPcmBridgeDescriptorLeakTests measures descriptors before and after a
// run, so any other test opening a pipeline concurrently lands in that measurement and makes it read as a leak
// (or masks a real one). Collections run sequentially so those readings mean something.
[assembly: CollectionBehavior(DisableTestParallelization = true)]
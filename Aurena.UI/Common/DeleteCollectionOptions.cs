// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core;

namespace Aurena.UI.Common;

// The outcome of the shared delete-collection confirmation: how far the user asked the delete to reach on
// disk. Public because it crosses out of this assembly into the feature plugins (Albums, Retro) that reuse
// DeleteCollectionDialog. A null result from the dialog means the delete was cancelled.
public record DeleteCollectionOptions(FileDeletionScope Scope);

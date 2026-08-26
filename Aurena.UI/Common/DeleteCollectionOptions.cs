// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
namespace Aurena.UI.Common;

// The outcome of the shared delete-collection confirmation: whether the user also asked for the files on
// disk to be removed. Public because it crosses out of this assembly into the feature plugins (Albums,
// Retro) that reuse DeleteCollectionDialog. A null result from the dialog means the delete was cancelled.
public record DeleteCollectionOptions(bool DeleteFiles);

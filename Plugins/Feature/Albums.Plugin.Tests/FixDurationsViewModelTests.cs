// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Tools.DurationFix;
using Aurena.Testing;
using Microsoft.Extensions.Logging.Abstractions;

namespace Albums.Plugin.Tests;

// The fix dialog can only be closed once it is complete, so however the background run ends it has to
// leave the dialog complete or the user is stuck looking at it.
public sealed class FixDurationsViewModelTests
{
    private readonly FixDurationsViewModel _viewModel = new(new ImmediateDispatcher());

    [Fact]
    public async Task RunAsync_WhenTheRunFinishes_CompletesWithItsCounts()
    {
        // Arrange
        Task<DurationFixResult> Run(IProgress<DurationFixProgress> progress, CancellationToken ct)
            => Task.FromResult(new DurationFixResult(2, 3, 1));

        // Act
        await _viewModel.RunAsync(Run, NullLogger.Instance);

        // Assert
        Assert.True(_viewModel.IsComplete);
        Assert.False(_viewModel.IsFailed);
        Assert.Equal(2, _viewModel.FixedCount);
        Assert.Equal(3, _viewModel.UnchangedCount);
        Assert.Equal(1, _viewModel.FailedCount);
    }

    [Fact]
    public async Task RunAsync_WhenTheRunThrows_CompletesSoTheDialogCanClose()
    {
        // Arrange
        Task<DurationFixResult> Run(IProgress<DurationFixProgress> progress, CancellationToken ct)
            => throw new InvalidOperationException("scope could not be resolved");

        // Act
        await _viewModel.RunAsync(Run, NullLogger.Instance);

        // Assert
        Assert.True(_viewModel.IsComplete);
        Assert.True(_viewModel.IsFailed);
    }
}

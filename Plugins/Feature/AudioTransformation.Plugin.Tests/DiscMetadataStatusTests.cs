// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Reactive;
using System.Reactive.Linq;
using AudioTransformation.Plugin.CdRipper;
using AudioTransformation.Plugin.Data.Models;
using AudioTransformation.Plugin.Encoding;
using Aurena.Core;
using Aurena.Testing;
using Aurena.Workflow.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using ReactiveUI;

namespace AudioTransformation.Plugin.Tests;

// A failed online lookup is worded for the reader, never as the HTTP client's own message.
public sealed class DiscMetadataStatusTests : IDisposable
{
    private readonly IDiscService _discService = Substitute.For<IDiscService>();
    private readonly RipperPluginViewModel _vm;

    public DiscMetadataStatusTests()
    {
        _vm = new RipperPluginViewModel(
            _discService, Substitute.For<ICdRipSubmissionService>(), Substitute.For<IWorkflowEngine>(),
            Substitute.For<IEncodingProfileService>(), Substitute.For<IMediaPoolService>(), new SyncBus(),
            new CdRipperSettings(), new ImmediateDispatcher(), NullLogger<RipperPluginViewModel>.Instance);
    }

    public void Dispose() => _vm.Dispose();

    [Fact]
    public async Task LoadingADisc_whoseLookupFailed_saysSoInPlainWords()
    {
        _discService.LoadDiscAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new Disc { MetadataLookupFailed = true });

        await ((ReactiveCommand<Unit, Unit>)_vm.LoadDiscCommand).Execute();

        Assert.Equal(RipperPluginViewModel.MetadataLookupFailedMessage, _vm.StatusMessage);
    }

    [Fact]
    public async Task LoadingADisc_whoseLookupSucceeded_showsNoStatus()
    {
        _discService.LoadDiscAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new Disc { Title = "Abbey Road", Artist = "The Beatles" });

        await ((ReactiveCommand<Unit, Unit>)_vm.LoadDiscCommand).Execute();

        Assert.Equal(string.Empty, _vm.StatusMessage);
    }
}

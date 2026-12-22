// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Runtime.InteropServices;
using AudioTransformation.Plugin.Encoding;
using AudioTransformation.Plugin.TrackSplitter;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Task = System.Threading.Tasks.Task;

namespace AudioTransformation.Plugin.Tests;

// Cutting a segment pumps a GStreamer pipeline until it posts end-of-stream or an error, and a pipeline that
// posts neither used to be waited on for ever (see GStreamerAudioEncoderStallTests for the CI hang that
// taught us this). The encoder was guarded; the segment cut, which runs first in every split, was not.
//
// The wedge is the output: the cut writes into a FIFO nobody reads, so the filesink fills the kernel's pipe
// buffer and blocks mid-stream — after pre-roll, with the pipeline quiet from then on. The test holds the
// FIFO open read-write so the writer's open does not block, and drains it only well after the patience has
// expired, because tearing the pipeline down joins the blocked write.
//
// Requires GStreamer and a POSIX mkfifo.
public sealed class TrackExtractionStallTests : IDisposable
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan DrainAfter = TimeSpan.FromSeconds(6);
    private static readonly TimeSpan TestDeadline = TimeSpan.FromSeconds(60);

    private readonly string _root = Path.Combine(Path.GetTempPath(), $"aurena-stall-{Guid.NewGuid():N}");

    public TrackExtractionStallTests()
    {
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, true);
        }
    }

    [Fact]
    public async Task A_cut_whose_pipeline_goes_quiet_without_ending_is_given_up_on()
    {
        // Arrange
        if (OperatingSystem.IsWindows() || !GStreamerAvailable())
        {
            return;
        }

        var source = Path.Combine(_root, "long.wav");
        TrackExtractionProfileTests.WriteSineWav(source, TestData.SourceSeconds);
        var fifo = Path.Combine(_root, "sink.fifo");
        MakeFifo(fifo);

        using var drain = new FifoDrain(fifo, DrainAfter);
        var service = new TrackExtractionService(
            TestGStreamer.Runtime,
            Substitute.For<IAudioEncoder>(),
            Substitute.For<IEncodingProfileService>(),
            NullLogger<TrackExtractionService>.Instance,
            TimeProvider.System,
            Patience);

        // Act
        var cut = Task.Run(
            () => service.CutSegmentToWavAsync(
                source, fifo, TimeSpan.Zero, TimeSpan.FromSeconds(TestData.SourceSeconds), null,
                CancellationToken.None),
            CancellationToken.None);
        var finished = await Task.WhenAny(cut, Task.Delay(TestDeadline));

        // Assert
        Assert.Same(cut, finished);
        await Assert.ThrowsAsync<TimeoutException>(() => cut);
    }

    private static bool GStreamerAvailable()
    {
        try
        {
            _ = TestGStreamer.Runtime;
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static void MakeFifo(string path)
    {
        if (mkfifo(path, 0x1A4) != 0) // 0644
        {
            throw new IOException($"mkfifo failed for {path} (errno {Marshal.GetLastPInvokeError()})");
        }
    }

    [DllImport("libc", SetLastError = true)]
    private static extern int mkfifo(string path, uint mode);

    private static class TestData
    {
        // Long enough that the WAV cut is far larger than any kernel pipe buffer.
        public const int SourceSeconds = 60;
    }
}

/// <summary>
///     Holds a FIFO open read-write without reading it, then drains it after a delay. Holding it open stops the
///     writer's open from blocking; not reading is what fills the kernel buffer and wedges the writer; the
///     late drain is what lets a blocked writer be torn down.
/// </summary>
internal sealed class FifoDrain : IDisposable
{
    private const int ReadWrite = 2;
    private readonly Task _drain;
    private readonly int _fd;
    private readonly CancellationTokenSource _stop = new();

    public FifoDrain(string path, TimeSpan after)
    {
        var nonBlocking = OperatingSystem.IsMacOS() ? 0x4 : 0x800;
        _fd = open(path, ReadWrite | nonBlocking);
        if (_fd < 0)
        {
            throw new IOException($"could not open {path} (errno {Marshal.GetLastPInvokeError()})");
        }

        _drain = Task.Run(async () =>
        {
            await Task.Delay(after);
            var buffer = new byte[65536];
            while (!_stop.IsCancellationRequested)
            {
                if (read(_fd, buffer, (nuint)buffer.Length) <= 0)
                {
                    await Task.Delay(10);
                }
            }
        });
    }

    public void Dispose()
    {
        _stop.Cancel();
        _drain.Wait(TimeSpan.FromSeconds(5));
        close(_fd);
    }

    [DllImport("libc", SetLastError = true)]
    private static extern int open(string path, int flags);

    [DllImport("libc", SetLastError = true)]
    private static extern nint read(int fd, byte[] buffer, nuint count);

    [DllImport("libc")]
    private static extern int close(int fd);
}

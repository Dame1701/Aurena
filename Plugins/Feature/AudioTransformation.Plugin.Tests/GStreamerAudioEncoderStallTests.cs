// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using AudioTransformation.Plugin.Encoding;
using AudioTransformation.Plugin.Encoding.Formats.Flac;
using Aurena.Audio.GStreamer.Native;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Stream = System.IO.Stream;
using Task = System.Threading.Tasks.Task;

namespace AudioTransformation.Plugin.Tests;

// The pump loops wait for end-of-stream or an error. A pipeline that posts neither was not a case they had:
// the loop simply went round again, for ever. That is what wedged CI on 2026-09-28 — the test step produced
// its last line 51 seconds in and the job was cancelled at 59:59, 57 minutes of silence later — and the same
// wedge in the app hangs a rip or a stream with no way out but killing the process.
//
// Driven through the appsrc path on purpose. A file-sourced stall would have to block filesrc inside a read()
// syscall, and tearing that pipeline down blocks too (SetState(Null) joins the streaming thread), so such a
// test would swap a hang in the loop for a hang in the teardown and tell us nothing. Feeding appsrc from a
// stream we control stalls the pipeline just as truly and unwinds cleanly, because the push we cancel is our
// own.
//
// Requires GStreamer + flacenc, like the rest of this suite.
public sealed class GStreamerAudioEncoderStallTests
{
    // Short enough to keep the suite quick, long enough to be well clear of pre-roll. Production uses a minute
    // (PipelineStallGuard.DefaultPatience); what is under test is the bound existing, not its size.
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(1);

    // The test's own patience, an order of magnitude past the encoder's: if the encoder is going to give up it
    // has long since done so, and waiting beyond this only tells us it never will. It exists so that a missing
    // bound fails the test rather than hanging the whole run, which is exactly what it did to the agent.
    private static readonly TimeSpan TestDeadline = TimeSpan.FromSeconds(30);

    [GStreamerFact]
    public async Task A_pipeline_that_posts_neither_end_of_stream_nor_an_error_is_given_up_on()
    {
        if (!GStreamerAvailable())
        {
            return; // No usable GStreamer runtime here — skip.
        }

        var encoder = NewEncoder();
        var output = new MemoryStream();

        // Nothing is ever pushed into appsrc, so no buffer reaches the sink, and appsrc is never told the
        // stream ended — the pipeline sits in pre-roll posting nothing at all.
        using var pcm = new NeverReadableStream();
        using var safety = new CancellationTokenSource();

        // Task.Run, not a bare call. The drain loop only awaits when it has a sample to write, so a pipeline
        // producing nothing goes round for ever without ever reaching an await — and an `async` method that
        // never awaits runs on its caller's thread. Called directly, a wedged encode would therefore hang this
        // test method rather than hand back a task to race, and the deadline below would never be reached.
        // (Worth knowing about the production callers too: a wedged stream blocks the request thread serving
        // it, not just a task in the background.)
        var encode = Task.Run(
            () => encoder.EncodePcmToStreamAsync(pcm, 44100, 2, output, FlacProfile(), 0, safety.Token),
            CancellationToken.None);
        try
        {
            var finished = await Task.WhenAny(encode, Task.Delay(TestDeadline));

            Assert.Same(encode, finished);
            await Assert.ThrowsAsync<TimeoutException>(() => encode);
        }
        finally
        {
            await safety.CancelAsync();
            try
            {
                await encode;
            }
            catch (Exception)
            {
                // The test has already made its assertion; this only unwinds a still-running encode.
            }
        }
    }

    // The bound is a stall, not a deadline. A slow source is quiet between one buffer and the next for as long
    // as it likes, and the encode must run to completion — otherwise this "fix" would cut a long encode off
    // partway and call the result finished.
    //
    // The patience is measured on a clock the source itself moves, a tenth of the patience per chunk, not on
    // the wall clock. The source's pauses are pool timers, and on windows-latest the pool is starved by the
    // blocking GStreamer tests running beside this one: queued work has waited 2.2 s there, so a 100 ms pause
    // became a quiet second and the encode was given up on with the source still producing. What is under
    // test is how the guard counts quiet, not how promptly the thread pool runs a timer.
    [GStreamerFact]
    public async Task A_slow_source_that_keeps_producing_is_never_given_up_on()
    {
        if (!GStreamerAvailable())
        {
            return; // No usable GStreamer runtime here — skip.
        }

        var clock = new ManualClock();
        var encoder = NewEncoder(clock);
        var output = new MemoryStream();

        // Twenty chunks, each a tenth of the encoder's patience after the last: twice its patience in total, but
        // never quiet for more than a tenth of it.
        using var pcm = new DripFedStream(
            SinePcm(chunks: 20), TimeSpan.FromMilliseconds(100), () => clock.Advance(Patience / 10));

        await encoder.EncodePcmToStreamAsync(pcm, 44100, 2, output, FlacProfile(), 0, CancellationToken.None);

        var written = output.ToArray();
        Assert.Equal("fLaC"u8.ToArray(), written[..4]);
        Assert.True(written.Length > 1024, $"output was only {written.Length} bytes — the encode was cut short");
    }

    // The clock and the patience are constructor parameters so the tests above can shorten the wait, and they
    // are optional so the container need not know about either. Nothing else resolves this type from a real
    // ServiceProvider, so without this an unresolvable parameter would first be heard about as a failure to
    // start the app.
    [GStreamerFact]
    public void The_container_can_still_build_the_encoder()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(TestGStreamer.Runtime);
        services.AddSingleton<IEncodingFormatDescriptor, FlacFormatDescriptor>();
        services.AddSingleton<IAudioEncoder, GStreamerAudioEncoder>();

        using var provider = services.BuildServiceProvider();

        Assert.IsType<GStreamerAudioEncoder>(provider.GetRequiredService<IAudioEncoder>());
    }

    private static GStreamerAudioEncoder NewEncoder(TimeProvider? clock = null) =>
        new(TestGStreamer.Runtime, [new FlacFormatDescriptor()], NullLogger<GStreamerAudioEncoder>.Instance,
            clock ?? TimeProvider.System, Patience);

    private static EncodingProfileItem FlacProfile()
    {
        var descriptor = new FlacFormatDescriptor();
        return new EncodingProfileItem
        {
            Id = Guid.NewGuid(),
            Name = "FLAC",
            Format = EncodingFormat.Flac,
            Data = descriptor.CreateDefaultData()
        };
    }

    private static bool GStreamerAvailable()
    {
        try
        {
            return GstElement.IsAvailable("flacenc");
        }
        catch
        {
            return false;
        }
    }

    /// <summary>One chunk of 44.1 kHz 16-bit stereo sine per entry, as raw interleaved S16LE.</summary>
    private static byte[][] SinePcm(int chunks)
    {
        const int sampleRate = 44100;
        const int channels = 2;
        // A twentieth of a second of audio per chunk, which keeps a chunk under the 16 KB buffer the pump reads
        // into — a chunk bigger than that read would be silently split across two pushes.
        const int framesPerChunk = sampleRate / 20;

        var result = new byte[chunks][];
        var frame = 0;
        for (var chunk = 0; chunk < chunks; chunk++)
        {
            var buffer = new byte[framesPerChunk * channels * sizeof(short)];
            var offset = 0;
            for (var i = 0; i < framesPerChunk; i++, frame++)
            {
                var sample = (short)(Math.Sin(2 * Math.PI * 440 * frame / sampleRate) * short.MaxValue * 0.5);
                for (var channel = 0; channel < channels; channel++)
                {
                    BitConverter.TryWriteBytes(buffer.AsSpan(offset), sample);
                    offset += sizeof(short);
                }
            }

            result[chunk] = buffer;
        }

        return result;
    }
}

/// <summary>
///     A stream that never yields a byte and never ends — the reader waits until it is cancelled. Stands in for
///     a source that has wedged: a synthesiser that stopped producing, a network read that will never return.
/// </summary>
internal sealed class NeverReadableStream : Stream
{
    public override bool CanRead => true;
    public override bool CanSeek => false;
    public override bool CanWrite => false;
    public override long Length => throw new NotSupportedException();

    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    public override async ValueTask<int> ReadAsync(
        Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        await Task.Delay(Timeout.Infinite, cancellationToken);
        return 0;
    }

    public override int Read(byte[] buffer, int offset, int count) =>
        ReadAsync(buffer.AsMemory(offset, count)).AsTask().GetAwaiter().GetResult();

    public override void Flush()
    {
    }

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
}

/// <summary>
///     A stream that hands over its chunks one at a time with a pause in between, so the pipeline is repeatedly
///     quiet for a while and then fed — a slow source rather than a wedged one. <paramref name="handingOver" />
///     runs as each chunk is handed over.
/// </summary>
internal sealed class DripFedStream(byte[][] chunks, TimeSpan gap, Action handingOver) : Stream
{
    private int _next;

    public override bool CanRead => true;
    public override bool CanSeek => false;
    public override bool CanWrite => false;
    public override long Length => throw new NotSupportedException();

    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    public override async ValueTask<int> ReadAsync(
        Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        if (_next >= chunks.Length)
        {
            return 0;
        }

        await Task.Delay(gap, cancellationToken);

        var chunk = chunks[_next];
        if (chunk.Length > buffer.Length)
        {
            throw new InvalidOperationException(
                $"the reader's buffer ({buffer.Length} bytes) is smaller than a chunk ({chunk.Length} bytes)");
        }

        _next++;
        handingOver();
        chunk.CopyTo(buffer.Span);
        return chunk.Length;
    }

    public override int Read(byte[] buffer, int offset, int count) =>
        ReadAsync(buffer.AsMemory(offset, count)).AsTask().GetAwaiter().GetResult();

    public override void Flush()
    {
    }

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
}

/// <summary>A clock that stands still until it is told to move.</summary>
internal sealed class ManualClock : TimeProvider
{
    private long _ticks = DateTimeOffset.UnixEpoch.UtcTicks;

    public override DateTimeOffset GetUtcNow() => new(Interlocked.Read(ref _ticks), TimeSpan.Zero);

    public void Advance(TimeSpan by) => Interlocked.Add(ref _ticks, by.Ticks);
}

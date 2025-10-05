using Gst;
using Task = System.Threading.Tasks.Task;
using Thread = System.Threading.Thread;
using Value = GLib.Value;

namespace Ripper.Plugin;

public class Ripper
{
    private const string DefaultDevice = "/dev/cdrom"; // or "/dev/sr0"
    
    public async Task Rip()
    {
        Application.Init();

        Console.WriteLine("🔍 Scanning CD for tracks...");
        var tracks = await DetectTracksAsync();

        if (tracks.Count == 0)
        {
            Console.WriteLine("❌ No audio tracks detected on CD.");
            return;
        }

        Console.WriteLine($"✅ Found {tracks.Count} track(s). Starting ripping...\n");

        var trackNum = 1;
        foreach (var track in tracks)
        {
            var output = $"track{trackNum:D2}.wav";
            Console.WriteLine($"🎵 Ripping track {trackNum} -> {output}");

            var success = await RipTrackAsync(track, output);

            if (success)
            {
                Console.WriteLine($"✅ Finished track {trackNum}");
            }
            else
            {
                Console.WriteLine($"⚠️ Skipped track {trackNum} due to error.");
            }

            Console.WriteLine();
            trackNum++;
        }

        Console.WriteLine("🎉 All done!");
    }

    private static Task<List<int>> DetectTracksAsync()
    {
        var tcs = new TaskCompletionSource<List<int>>();
        var tracks = new List<int>();

        Task.Run(() =>
        {
            for (var i = 1; i <= 99; i++)
            {
                var pipeline = new Pipeline($"probe-pipeline-track-{i}");

                var src = ElementFactory.Make("cdparanoiasrc", "src");
                var sink = ElementFactory.Make("fakesink", "sink");

                if (src == null || sink == null)
                {
                    Console.Error.WriteLine("❌ Missing required GStreamer elements (check gstreamer1.0-cdparanoia).");
                    break;
                }

                src.SetProperty("device", new Value(DefaultDevice));
                src.SetProperty("track", new Value(i));
                src.SetProperty("num-buffers", new Value(1));

                pipeline.Add(src, sink);
                src.Link(sink);

                var found = false;
                var errorOccurred = false;
                var bus = pipeline.Bus;
                bus.AddSignalWatch();
                
                bus.Message += (o, args) =>
                {
                    switch (args.Message.Type)
                    {
                        case MessageType.StreamStart:
                            found = true;
                            break;
                        case MessageType.Error:
                            errorOccurred = true;
                            break;
                    }
                };

                pipeline.SetState(State.Playing);
                
                // Wait for messages to be processed
                var timeout = 0;
                while (!found && !errorOccurred && timeout < 20) // 2 seconds max
                {
                    Thread.Sleep(100);
                    timeout++;
                }

                pipeline.SetState(State.Null);
                bus.RemoveSignalWatch();
                pipeline.Dispose();

                if (found)
                {
                    tracks.Add(i);
                }
                else
                {
                    // No more tracks available
                    break;
                }
            }

            tcs.SetResult(tracks);
        });

        return tcs.Task;
    }

    private static Task<bool> RipTrackAsync(int track, string outputFile)
    {
        var tcs = new TaskCompletionSource<bool>();

        // Build the pipeline: cdparanoiasrc -> audioconvert -> wavenc -> filesink
        var pipeline = new Pipeline($"rip-track-{track}");

        var src = ElementFactory.Make("cdparanoiasrc", "src");
        var convert = ElementFactory.Make("audioconvert", "convert");
        var encoder = ElementFactory.Make("wavenc", "encoder");
        var sink = ElementFactory.Make("filesink", "sink");

        if (src == null || convert == null || encoder == null || sink == null)
        {
            Console.Error.WriteLine("❌ Failed to create one or more GStreamer elements.");
            tcs.SetResult(false);
            return tcs.Task;
        }

        src.SetProperty("device", new Value(DefaultDevice));
        src.SetProperty("track", new Value(track));
        sink.SetProperty("location", new Value(outputFile));

        pipeline.Add(src, convert, encoder, sink);
        src.Link(convert);
        convert.Link(encoder);
        encoder.Link(sink);

        var bus = pipeline.Bus;
        bus.AddSignalWatch();
        bus.Message += (o, args) =>
        {
            var msg = args.Message;
            switch (msg.Type)
            {
                case MessageType.Eos:
                    pipeline.SetState(State.Null);
                    tcs.SetResult(true);
                    break;

                case MessageType.Error:
                    msg.ParseError(out var err, out var debug);
                    Console.Error.WriteLine($"\n❌ Error ripping track {track}: {err.Message}");
                    if (!string.IsNullOrEmpty(debug))
                        Console.Error.WriteLine(debug);
                    pipeline.SetState(State.Null);
                    tcs.SetResult(false);
                    break;
            }
        };

        // Start ripping
        pipeline.SetState(State.Playing);

        // Progress monitoring loop
        Task.Run(async () =>
        {
            while (!tcs.Task.IsCompleted)
            {
                try
                {
                    if (pipeline.QueryPosition(Format.Time, out long position) &&
                        pipeline.QueryDuration(Format.Time, out long duration) &&
                        duration > 0)
                    {
                        var progress = (double)position / duration * 100.0;
                        Console.Write($"\rProgress: {progress:0.0}%   ");
                    }
                }
                catch { /* ignore transient query failures */ }

                await Task.Delay(500);
            }
        });

        return tcs.Task;
    }
}
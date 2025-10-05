using System;
using System.Runtime.InteropServices;
using Gst;
using Gst.App;

namespace AudioCDReader
{
    class Program
    {
        static void Main(string[] args)
        {
            // Initialize GStreamer
            Application.Init(ref args);

            // Check which CD elements are available
            AudioCDReader.CheckAvailableElements();
            Console.WriteLine();

            // Create CD reader
            var cdReader = new AudioCDReader("/dev/cdrom");
            
            // Read track 1 to a file
            //cdReader.ExtractTrack(1, "track01.wav");
            cdReader.ExtractTrackToOgg(1, "test.ogg");
            
            // Or list all tracks
            cdReader.ListTracks();
        }
    }

    public class AudioCDReader
    {
        private string device;
        private Pipeline pipeline;
        private Element cdparanoia;
        private GLib.MainLoop mainLoop;

        public AudioCDReader(string cdDevice = "/dev/cdrom")
        {
            device = cdDevice;
        }

        public static void CheckAvailableElements()
        {
            Console.WriteLine("Checking available CD reading elements:\n");
            
            string[] cdElements = { "cdparanoiasrc", "cdparanoia", "cdiocddasrc", "cddabasesrc" };
            
            foreach (var name in cdElements)
            {
                var element = ElementFactory.Make(name, "test");
                if (element != null)
                {
                    Console.WriteLine($"✓ {name} - Available");
                    element.Dispose();
                }
                else
                {
                    Console.WriteLine($"✗ {name} - Not found");
                }
            }
            
            Console.WriteLine("\nTo inspect a specific element, run:");
            Console.WriteLine("gst-inspect-1.0 <element-name>");
        }

        public void ListTracks()
        {
            Console.WriteLine("Querying CD tracks...\n");

            // Unfortunately, GstSharp has limited TOC API support
            // The most reliable way is to use cdparanoia command line or try tracks 1-99
            
            Console.WriteLine("GStreamer C# bindings have limited CD TOC query support.");
            Console.WriteLine("\nTo get track information, use one of these methods:\n");
            Console.WriteLine("1. Command line: cdparanoia -Q");
            Console.WriteLine("2. Command line: cdrdao disk-info --device /dev/cdrom");
            Console.WriteLine("3. Try extracting tracks 1-20 (most CDs have fewer than 20 tracks)");
            Console.WriteLine("\nExample usage:");
            Console.WriteLine("  cdReader.ExtractTrack(1, \"track01.wav\");");
            Console.WriteLine("  cdReader.ExtractTrack(2, \"track02.wav\");");
            Console.WriteLine("\nAlternatively, you can try to extract a track and see if it fails:");
            Console.WriteLine("  If the track doesn't exist, extraction will fail with an error.");
        }

        private void OnTocMessage(object o, MessageArgs args)
        {
            var msg = args.Message;

            switch (msg.Type)
            {
                case MessageType.Toc:
                    Console.WriteLine("TOC message received from CD (detailed parsing not available in GstSharp)");
                    break;
                    
                case MessageType.Tag:
                    var tags = msg.ParseTag();
                    Console.WriteLine("CD Tags:");
                    tags.Foreach((list, tag) =>
                    {
                        for (uint i = 0; i < list.GetTagSize(tag); i++)
                        {
                            var val = list.GetValueIndex(tag, i);
                            Console.WriteLine($"  {tag}: {val}");
                        }
                    });
                    break;
            }
        }

        public void ExtractTrack(int trackNumber, string outputFile)
        {
            Console.WriteLine($"Extracting track {trackNumber} to {outputFile}...");

            // Create pipeline
            pipeline = new Pipeline("cd-pipeline");

            // Create elements - try both possible names
            cdparanoia = ElementFactory.Make("cdparanoiasrc", "source");
            if (cdparanoia == null)
            {
                cdparanoia = ElementFactory.Make("cdparanoia", "source");
            }
            
            var audioConvert = ElementFactory.Make("audioconvert", "convert");
            var wavEnc = ElementFactory.Make("wavenc", "encoder");
            var fileSink = ElementFactory.Make("filesink", "sink");

            if (cdparanoia == null)
            {
                Console.WriteLine("Failed to create cdparanoia element.");
                Console.WriteLine("\nTry running: gst-inspect-1.0 cdparanoiasrc");
                Console.WriteLine("Or alternative: gst-inspect-1.0 cdiocddasrc");
                return;
            }
            
            if (audioConvert == null || wavEnc == null || fileSink == null)
            {
                Console.WriteLine("Failed to create pipeline elements.");
                return;
            }

            // Configure elements
            cdparanoia["device"] = device;
            cdparanoia["track"] = trackNumber;
            fileSink["location"] = outputFile;

            // Build pipeline
            pipeline.Add(cdparanoia, audioConvert, wavEnc, fileSink);

            if (!Element.Link(cdparanoia, audioConvert, wavEnc, fileSink))
            {
                Console.WriteLine("Failed to link elements.");
                return;
            }

            // Set up message handling
            var bus = pipeline.Bus;
            bus.AddSignalWatch();
            bus.Message += OnBusMessage;

            // Start playing
            var ret = pipeline.SetState(State.Playing);
            if (ret == StateChangeReturn.Failure)
            {
                Console.WriteLine("Failed to start pipeline.");
                return;
            }

            Console.WriteLine("Extraction started. Press Ctrl+C to stop.");

            // Run main loop
            mainLoop = new GLib.MainLoop();
            mainLoop.Run();

            // Cleanup
            pipeline.SetState(State.Null);
        }

        public void ExtractTrackToOgg(int trackNumber, string outputFile)
        {
            Console.WriteLine($"Extracting track {trackNumber} to {outputFile} (Ogg Vorbis)...");

            pipeline = new Pipeline("cd-ogg-pipeline");

            // Create elements - try both possible names
            cdparanoia = ElementFactory.Make("cdparanoiasrc", "source");
            if (cdparanoia == null)
            {
                cdparanoia = ElementFactory.Make("cdparanoia", "source");
            }
            
            var audioConvert = ElementFactory.Make("audioconvert", "convert");
            var vorbisEnc = ElementFactory.Make("vorbisenc", "encoder");
            var oggMux = ElementFactory.Make("oggmux", "muxer");
            var fileSink = ElementFactory.Make("filesink", "sink");

            if (cdparanoia == null)
            {
                Console.WriteLine("Failed to create cdparanoia element.");
                return;
            }
            
            if (audioConvert == null || vorbisEnc == null || 
                oggMux == null || fileSink == null)
            {
                Console.WriteLine("Failed to create pipeline elements.");
                return;
            }

            // Configure elements
            cdparanoia["device"] = device;
            cdparanoia["track"] = trackNumber;
            vorbisEnc["quality"] = 0.5; // Quality setting (0.0 to 1.0)
            fileSink["location"] = outputFile;

            // Build pipeline
            pipeline.Add(cdparanoia, audioConvert, vorbisEnc, oggMux, fileSink);

            if (!Element.Link(cdparanoia, audioConvert, vorbisEnc, oggMux, fileSink))
            {
                Console.WriteLine("Failed to link elements.");
                return;
            }

            // Set up message handling
            var bus = pipeline.Bus;
            bus.AddSignalWatch();
            bus.Message += OnBusMessage;

            // Start extraction
            pipeline.SetState(State.Playing);

            mainLoop = new GLib.MainLoop();
            mainLoop.Run();

            pipeline.SetState(State.Null);
        }

        private void OnBusMessage(object o, MessageArgs args)
        {
            var msg = args.Message;

            switch (msg.Type)
            {
                case MessageType.Eos:
                    Console.WriteLine("\nExtraction complete!");
                    if (mainLoop != null)
                        mainLoop.Quit();
                    break;

                case MessageType.Error:
                    msg.ParseError(out GLib.GException err, out string debug);
                    Console.WriteLine($"Error: {err.Message}");
                    Console.WriteLine($"Debug: {debug}");
                    if (mainLoop != null)
                        mainLoop.Quit();
                    break;

                case MessageType.StateChanged:
                    if (msg.Src == pipeline)
                    {
                        msg.ParseStateChanged(out State oldState, out State newState, out State pending);
                        Console.WriteLine($"Pipeline state: {oldState} -> {newState}");
                    }
                    break;

                case MessageType.Tag:
                    var tags = msg.ParseTag();
                    Console.WriteLine("Tags found:");
                    tags.Foreach((list, tag) =>
                    {
                        Console.WriteLine($"  {tag}: {list.GetValueIndex(tag, 0)}");
                    });
                    break;
            }
        }

        public void Stop()
        {
            if (pipeline != null)
            {
                pipeline.SetState(State.Null);
            }
        }
    }
}